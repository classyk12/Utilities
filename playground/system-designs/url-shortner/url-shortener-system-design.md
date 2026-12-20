# System Design: URL Shortener

A worked system design exercise for a read-heavy URL shortening service, covering requirements, capacity planning, APIs, short-code generation, caching, storage, reliability, asynchronous analytics and scaling trade-offs.

> This is a learning-oriented reference design developed from a mock interview and subsequent review. It is not a benchmarked or implemented production system. Numbers such as cache hit rate, server capacity and latency budgets are planning assumptions to validate through load and failure testing.

## 1. Requirements and scope

A URL shortener accepts a destination URL, allocates a unique short code and returns a compact URL. Visiting the short URL redirects the client to the original destination.

Example: `https://short.example/00aB1x9Z` → `https://example.com/articles/system-design`.

### Functional requirements

1. Create a short URL from a valid HTTP(S) destination.
2. Resolve a short code and redirect the browser to its destination.
3. Return a basic click count for an existing short URL.

### MVP boundaries

| In scope | Out of scope |
|---|---|
| System-generated, globally unique short codes | Custom aliases |
| Permanent, immutable destination mappings | User-driven edits, expiration or deletion |
| Basic aggregate click counts | User accounts, dashboards, geo/device analytics |
| Abuse detection, moderation and rate limiting | Advanced personalization and reporting |

The same destination may have multiple short codes. A code maps to exactly one destination and is never reused. Operational blocking for abuse is an explicit exception to normal availability; the mapping itself need not be deleted. The product owner should confirm moderation policy and whether anonymous click counts may be publicly accessible.

Five years is the capacity planning horizon, not an automatic expiry policy. Links continue to work beyond that horizon; forecast storage accordingly.

### Non-functional requirements

| Target | Proposed service objective |
|---|---|
| Redirect availability | 99.99% of eligible requests served correctly over a rolling measurement window (~52.6 minutes/year equivalent for time-based availability). Exclude invalid/nonexistent/blocked codes and legitimate rate-limit rejections; include unexpected 5xx/timeouts. |
| Redirect latency | p95 ≤ 120 ms end-to-end; proposed p99 ≤ 250 ms under expected normal load, measured until the shortener's response, not destination page load. Cache lookup itself should be much faster. Validate measurement geography. |
| Mapping consistency | Atomic unique creation and read-your-writes: an acknowledged link immediately resolves. Never return a destination for the wrong code. |
| Mapping durability | RPO = 0 acknowledged mappings lost within the designed single-AZ/primary failure domain; RTO target ≤ 1 minute. |
| Analytics | Eventual consistency; normal freshness target ≤ 60 seconds (proposed). RPO ≤ 15 minutes of events in defined failure scenarios; RTO ≤ 60 minutes. |
| Security | Validate input; rate-limit by endpoint; abuse detection and controlled access to infrastructure. |

**RPO** is the maximum acceptable loss of data measured in time. **RTO** is the maximum target time to restore a function. Neither is the same as the availability SLO. A 99.99% SLO does not itself guarantee recovery from every outage within one minute.

These are proposed design targets. Regional disaster objectives require an explicit decision: either accept a separate nonzero regional RPO (async DR), or pay the availability/write-latency cost of synchronous cross-region durability. The regional section below explains both. An RPO of zero across *all* failure domains cannot be assumed from local replicas.

## 2. Capacity planning

### Scenario A — Primary interview workload

| Input | Value |
|---|---:|
| Daily active users | 100 million (context; QPS derived from actual request counts below) |
| New short links/day | 1 million |
| Redirects/day | 100 million |
| Read:write ratio | 100:1 for mapping requests |
| Mapping size | 500 bytes average |
| Planning horizon | 5 years |
| Peak factors | 3× creations, 5× redirects |

Use decimal units for storage (1 GB = 10^9 B, 1 TB = 1,000 GB) and 365-day years for estimates.

### Traffic

There are 86,400 seconds/day.

| Workload | Daily traffic / 86,400 | Average QPS | Peak factor | Peak QPS |
|---|---:|---:|---:|---:|
| Create mapping | 1,000,000 / 86,400 | 11.57 | 3× | 34.72 (~36 design target) |
| Redirect | 100,000,000 / 86,400 | 1,157.41 | 5× | 5,787.04 |

This is read-heavy for mappings, but the analytics path may receive an event for every successful redirect. Analytics-fetch traffic was not provided; size separately after measurement. Peak factors are assumptions, not universal rules.

### Storage

| Calculation | Result |
|---|---:|
| 1M entries/day × 500 B | 500 MB/day |
| 0.5 GB/day × 365 | 182.5 GB/year |
| 182.5 GB × 5 | 912.5 GB raw mapping data |
| 1M × 365 × 5 | 1.825 billion mappings |
| 912.5 GB × 1.40 | 1,277.5 GB logical capacity |
| 1,277.5 GB × 3 copies | 3,832.5 GB physical capacity (~3.83 TB) |

Here 40% means **additional capacity relative to raw data**, assumed to cover mapping indexes and spare capacity together. Validate actual index/row/WAL overhead. It does not mean 40% disk space free. If the requirement were 40% free space before indexes, the calculation would be 912.5 / 0.60 × 3 ≈ 4.56 TB, with indexes and other overhead added to the base first. A replica count of three means three total copies including the primary. Backups, WAL, logs, cache, analytics, and optional regional DR copies are separate budgets.

### Application instances and failure capacity

Assume one measured/benchmarked redirect instance safely sustains 1,000 requests/sec at the latency target.

- Minimum = ceil(5,787.04 / 1,000) = 6 instances.
- Illustrative HA deployment: 12 instances (2× the minimum), spread as four per each of three AZs. After one AZ failure, eight instances remain, supporting 8,000 QPS at the assumed budget.
- Auto-scale using latency, in-flight requests, CPU and dependency saturation; capacity per instance must be benchmarked including cache misses and event publishing.
- Creation capacity, queue workers, failover and retry amplification should be evaluated separately. Counts are not exact machine recommendations.

### Storage placement

Start with one logical PostgreSQL mapping cluster, a synchronous standby configuration and failover routing; at ~35 peak mapping creations/s, write throughput alone does not justify sharding. Check index size, IOPS, tail latency, maintenance, restore time and growth at 1.825B records.

Illustrative future sharded layout if benchmarks demand separate physical shards:

| Item | Calculation | Result |
|---|---|---:|
| Logical capacity needed | 912.5 GB × 1.4 | 1,277.5 GB |
| Target logical shard allocation | Assumption | 150 GB |
| Logical shards | ceil(1,277.5 / 150) | 9 |
| Physical shard copies | 9 × 3 | 27 |
| Total allocated shard storage | 27 × 150 GB | 4.05 TB |
| Minimum illustrative placement | 3 AZs; one copy of every shard per AZ | 9 copies/AZ |

This could be placed on at least three storage nodes (one per AZ, 1.35 TB allocated per node), or more to distribute I/O and limit blast radius. The three-node shape is not proof of sufficient IOPS; reserve additional space for WAL/maintenance and validate recovery time. Partitioning a table inside one database is different from independently scaling a shard on a separate node.

### Cache and analytics budget

At an assumed 90% *combined* mapping-cache hit rate:

- Peak backing-store lookups ≈ 5,787 × 10% ≈ 579/s (plus creates).
- At 0% hits, ≈ 5,787/s, before retries: roughly 10× the normal database read load. Do not blindly bypass cache when it fails.
- If 10 million hot mappings are cached at ~500 B each, raw cached values occupy 5 GB before Redis metadata, key overhead, replicas and headroom. Size to the measured working set and skew, not all 1.825B mappings.
- Analytics traffic ≈ 100M click events/day if each successful redirect emits one event. With an illustrative 100 B/event, the payload alone is ~10 GB/day, or 70 GB for a seven-day replay horizon. All raw events retained for five years would be ~18.25 TB: not part of the basic counter-only design.
- One hour of backlog at 5,787 events/s is ~20.8M events (~2.08 GB payload at 100 B each). Broker overhead, redundancy, durable producer buffers and deduplication records are extra. Size workers above sustained arrival rate so backlog drains.
- Store one aggregate row per clicked link and size that store independently. At an illustrative 64 B per counter row and all 1.825B links clicked, the raw upper estimate is ~117 GB before indexes/replicas. Keep dedupe IDs for the entire supported retry/replay window; reject or reconcile older replays rather than silently double-count them.

### Scenario B — Alternative high-throughput exercise (not the interview workload)

Assume normal total traffic of 200,000 requests/s and peak total traffic of 1,000,000 requests/s, with 100:1 reads:writes and no other request types in that total.

| Traffic level | Writes (total / 101) | Reads (total × 100 / 101) |
|---|---:|---:|
| Normal 200,000/s | ~1,980/s | ~198,020/s |
| Peak 1,000,000/s | ~9,901/s | ~990,099/s |

This is substantially larger than Scenario A. At 90% cache hits, peak backing-store mapping reads would still be ~99,010/s, plus ~9,901 creates/s. Re-evaluate global ID allocation, cache capacity, partitioned mapping store and event ingestion. Do not assume a single PostgreSQL node sustains the load without benchmarks. Daily storage cannot be derived from peak RPS alone; duration and traffic distribution are required. If the normal rate were sustained, the daily creation volume would already be much larger than 1M/day.

## 3. External API

| Operation | Method and path | Success | Main errors |
|---|---|---|---|
| Create | POST /api/links | 201 Created, JSON short URL/code | 400 invalid destination; 403 blocked URL; 409 idempotency key reused with a different payload; 429 limited; 503 temporary dependency failure |
| Redirect | GET /{code} | 302 Found, Location destination | 404 unknown code; 403 blocked code; 429 abuse throttling; 503 resolution unavailable |
| Count | GET /api/links/{code}/analytics | 200 OK, click count | 404 unknown code; 403 blocked/restricted; 429 limited; 503 analytics unavailable |

Example create:

~~~http
POST /api/links
Content-Type: application/json
Idempotency-Key: 8a19e781-62cc-49a2-a68a-496f94212ebe

{"longUrl":"https://example.com/articles/system-design"}
~~~

~~~http
HTTP/1.1 201 Created
Content-Type: application/json
Location: https://short.example/00aB1x9Z

{"code":"00aB1x9Z","shortUrl":"https://short.example/00aB1x9Z"}
~~~

A redirect:

~~~http
GET /00aB1x9Z

HTTP/1.1 302 Found
Location: https://example.com/articles/system-design
Cache-Control: no-store
~~~

An analytics response:

~~~json
{"code":"00aB1x9Z","clickCount":42,"asOf":"2026-12-19T12:00:00Z"}
~~~

Return zero for a known link that has not yet been clicked. Do not let an analytics-store outage be mistaken for zero. For retries, persist a sufficiently random client idempotency key plus request fingerprint and resulting code atomically with creation, for a documented retention window (e.g., 24 hours). Replaying the same key/payload returns the original result; conflicting payloads return 409. This is distinct from preventing two different requests from allocating the same code.

For baseline analytics, select 302 plus `Cache-Control: no-store`: the service can observe each redirect request it serves. A 301 is heuristically cacheable; 302 alone does not guarantee an origin request if cache directives allow caching. The browser makes a separate request to the destination. Click counts represent successful redirects served by our system, not verified destination visits or unique users.

## 4. Data model and identifier generation

### Records

| Table/store | Key | Values |
|---|---|---|
| UrlMapping | short_code (primary key, case-sensitive) | long_url, created_at_utc, moderation_status |
| CreateRequest | idempotency_key (primary key) | request_fingerprint, short_code, created_at_utc, expires_at |
| ClickAggregate | short_code (primary key) | click_count BIGINT, last_clicked_at_utc, updated_at_utc |
| ProcessedClick / ProcessedBatch | event_id or batch_id (primary key) | processed_at_utc |

PostgreSQL can use a case-sensitive code collation/comparison, an 8-character ASCII code check, bounded URL input (e.g., 2,048 bytes after validation, subject to product policy), UTC timestamps and suitable indexes. The 500-byte average is a sizing assumption, not a hard length limit. Use a 64-bit count because a viral persistent link could exceed a 32-bit counter. No user expiry field is needed for this MVP. Click aggregates are a separate persistence workload.

### Why Base62?

Base62 uses 0–9, A–Z and a–z. It provides many URL-safe symbols in a short fixed-length string. The alphabet and casing must be consistent at every layer (router, cache, database).

| Code length | Namespace size |
|---|---:|
| 6 | 62^6 = 56,800,235,584 (~56.8 billion) |
| 7 | 62^7 = 3,521,614,606,208 (~3.52 trillion) |
| 8 | 62^8 = 218,340,105,584,896 (~218 trillion) |

Namespace size is not a guarantee that random generation never collides. Even a large space can exhibit collisions due to the birthday effect. At 1.825B mappings, occupancy of the eight-character space is about 0.00084%; the next uniform random code still has a nonzero collision chance.

### Selected strategy: random eight-character code + atomic unique insert

1. Generate eight Base62 symbols with a cryptographically secure random generator and unbiased sampling.
2. Insert the code and mapping under a primary-key/unique constraint.
3. If and only if the failure is a short-code collision, generate a new candidate and retry with a bounded limit (e.g., five attempts). Alert on unexpectedly frequent collisions; return a retriable failure if the limit is exhausted.
4. Commit the mapping and idempotency result durably before acknowledging creation. Cache only committed data.

The database, not an application pre-check, is the final uniqueness authority: two concurrent writers can both observe that a candidate is absent, so the insert constraint must decide the winner.

Alternatives:

- **Unique sequence + Base62 encoding:** Fixed length by left-padding; collision-free while IDs are globally unique, fit within the namespace, and are never reused. Requires durable allocation and failover discipline; predictable codes are not secrets.
- **Snowflake-like ID:** Machine identity + timestamp + sequence; useful for distributed generation, but needs clock/worker-ID coordination and sufficient code length to represent the ID range.
- **Hash + truncate:** SHA-256 over destination plus a counter/nonce, encoded and truncated, can be viable with atomic uniqueness checks and retries. A salt does not eliminate collisions in a fixed-size output. Hashing is not encryption; MD5 is not suitable for adversarial security; bcrypt is deliberately expensive and inappropriate for this high-throughput identifier job.

Random short codes are not authorization tokens. Sensitive destinations require separate access control, which is out of MVP scope.

## 5. High-level architecture

Keep the initial deployment simple: stateless application instances may expose both APIs; separately scale redirect handlers and analytics workers if measurements justify it. CDN/WAF can initially provide TLS, routing and abuse controls without caching redirects. The app owns cache-aside access; the database is authoritative.

### Write path

~~~mermaid
flowchart LR
    C[Client] -->|POST /api/links| G[Gateway / LB]
    G --> A[Create handler]
    A --> V[Validation and code generation]
    V -->|Atomic insert + idempotency| P[(Mapping primary)]
    P -->|Synchronous durable commit| R[(AZ standby)]
    P -.->|Additional replica| R2[(AZ replica)]
    A -->|After commit: best-effort populate| K[(Redis)]
    A -->|201 short URL| C
~~~

### Read path and analytics path

~~~mermaid
flowchart LR
    C[Browser] -->|GET /code| G[Edge / Gateway / LB]
    G --> A[Redirect handler]
    A --> L{Local cache}
    L -->|Hit| H[Resolved mapping]
    L -->|Miss| K{Redis cache}
    K -->|Hit| H
    K -->|Miss| P[(Authoritative mapping store)]
    P -->|Found: fill caches| H
    P -->|Unknown: 404| A
    H -->|302 + Location| C
    H -.->|Click event, bounded handoff| B[Durable event buffer / publisher]
    B -.-> Q[(RabbitMQ)]
    Q --> W[Analytics worker]
    W -->|Atomic dedupe + increment| D[(Analytics DB)]
    W -.-> DLQ[(Dead-letter queue)]
    C -->|Separate request| DEST[Destination URL]
    C -->|GET analytics| API[Analytics handler]
    API -->|Aggregate lookup| D
~~~

Arrows represent logical request/data flow; synchronous operations and async event handling are explicitly separated. The mapping store is replicated across AZs; the diagram abstracts away the failover controller, connection routing and replica placement. The analytics handler checks mapping existence when an aggregate is missing. The buffer is not an unbounded in-memory fire-and-forget queue.

## 6. End-to-end request flows

### Create

1. Gateway authenticates infrastructure connections, applies anonymous endpoint-specific abuse limits and forwards to a healthy handler.
2. Validate syntax, scheme, size and cheap blocklist rules. Generate candidate; check idempotency and create the mapping in one database transaction.
3. Commit under the required durability policy; retry on code collision or bounded transient failures with the same idempotency key.
4. Best-effort populate cache and remove a negative entry for that code. A cache failure must not erase or invalidate an acknowledged mapping.
5. Return 201 only after the authoritative write is committed. Expensive reputation checks can run asynchronously provided there is a clear blocking/review policy; otherwise gate creation before serving.

### Redirect: cache hit and miss

1. Client calls GET /{code}. Edge and LB route to a healthy region/instance. A bounded timeout budget applies to the entire request.
2. Read L1 local cache; on miss, read shared Redis (L2). A valid hit skips the DB.
3. On miss, coalesce concurrent requests for the same code and query the indexed authoritative mapping store. A confirmed absent code returns 404; a timed-out/unavailable lookup returns 503, not 404.
4. Populate caches with committed mapping and moderation state. Return 302 with the correct Location. Honor block policy before serving a redirect.
5. Hand off a click event without waiting for an analytics counter update. A bounded, durable publication mechanism offers recovery; a synchronous enqueue/confirm still adds some latency, so budget it. Under sustained analytics failure, continue redirects and record/alert on loss rather than block indefinitely.

Read-your-writes matters even when a newly created link is not yet cached. Read misses against the authoritative primary or a replica known to have applied the required write; do not treat an arbitrary lagging replica's miss as definitive. Avoid negative caching in the initial design (or use short TTL and invalidate on create) to prevent newly allocated links from being temporarily invisible.

### Analytics: at-least-once delivery, idempotent updates

A click event contains an immutable eventId, shortCode, occurredAt and optional minimal source metadata. Generate a new event ID per legitimate redirect request; retries of the same publication reuse that ID.

- A publisher uses persistent messages, a replicated durable queue, confirms and bounded retries. Retain unconfirmed events in a durable spool where possible; restart/replay with the same ID.
- The worker begins a DB transaction, inserts eventId into a unique processed-events table, and increments the short code's count **only if** the insert succeeds; the transaction commits both changes or neither.
- Acknowledge the broker message after the transaction commits. If the worker crashes after commit but before acknowledgement, redelivery is a no-op for that event ID.
- Atomic increments prevent lost updates from concurrent workers, but **do not** prevent duplicate increments without deduplication.
- Bound retries with backoff and jitter; send poison messages to a DLQ with an alert and controlled replay. Handle duplicates during replay in the same way.
- At scale, aggregate events into batches/time buckets and use immutable batch IDs with atomic dedupe and aggregate updates. Coordinate batch formation durably; overlapping batch contents must not be counted twice. Avoid a single counter row becoming a hotspot for a viral link.
- Queue delay and publication failure have metrics and a data-loss budget. In-memory buffering alone cannot guarantee the stated RPO. For a strict no-loss event requirement, durably record each event before returning (adding latency). Here bounded loss is accepted for analytics.

## 7. Storage and scaling choices

### Mapping database

The dominant query is an exact lookup by short code (key → destination), not a relational join. A PostgreSQL primary keyed by short code is a reasonable baseline because it supplies transactional creation, unique constraints, indexed lookups, and replication. Given the low peak mapping create rate in Scenario A, use caching and benchmark the indexed DB before introducing distributed shards. A key-value store with conditional put and appropriate consistency is also a natural fit; it is attractive for very high throughput, managed partitioning, and predictable key lookups. Compare cost, consistency, operability and routing, not SQL vs NoSQL as a generic rule.

### Sharding when needed

- Use the short code as the routing input. For a fixed initial shard count, `hash(shortCode) % N` routes to exactly one shard. A unique constraint on that shard guarantees global code uniqueness because equal codes route to the same shard.
- Ordinary modulo remaps many keys if N changes. At growth, use stable virtual buckets/consistent hashing or managed partitioning and a versioned ownership map. Rebalance with migration, fencing/ownership transitions and verified lookup correctness. Requests must never independently create the same code on old and new owners.
- Range sharding on creation date or record count is not directly derivable from an arbitrary short code and can concentrate recent writes. An embedded shard prefix in generated codes is an alternative.
- Hashing distributes keys, not popularity: one viral code still maps to one owner. Replicate/cache hot values close to readers, and batch/shard analytics separately.
- With physical sharding, create idempotency must remain globally consistent too: either use a shared durable idempotency registry/coordinator, or use a deterministic request-to-shard allocation with candidate codes encoding that owner and an atomic local mapping/idempotency transaction. Do not split an implied atomic write across independent shards without a coordination strategy.
- Multi-AZ replicas per shard, verified health/failover and a shard-aware router are necessary; sharding alone does not remove single points of failure.

## 8. Caching design and first bottleneck

The first bottleneck to investigate at Scenario A is **database read capacity/IOPS during a sudden reduction in cache hit ratio**. At 90% hits, expected peak database reads are ~579/s. A cache outage or cold-cache event increases that to ~5,787/s, excluding retries. If this exceeds measured safe IOPS/connection capacity, DB latency grows, misses queue up and retries amplify load. Benchmark this hypothesis before asserting it is the actual first bottleneck. Viral links and analytics counter contention are separate risks.

| Layer | Strategy |
|---|---|
| L1 in-process | Tiny bounded hot-key cache; very short TTL (e.g., 30–60s) and moderation invalidation; reduces shared cache network/CPU pressure. |
| L2 Redis | Cache-aside by case-sensitive short code; example positive TTL 1 hour plus randomized jitter; memory limits with LFU eviction (approximate frequency-based). Replicas/cluster failover; not authoritative. |
| Edge/CDN | Baseline WAF and routing only; optional future edge handler/cache for viral immutable mappings, with click-event emission at edge and rapid moderation invalidation. |
| Browser | 302 with no-store in baseline; avoids browser cache bypassing our counting and blocking behavior. |

TTL = time until expiry; eviction = removal under memory pressure; invalidation = explicit removal/change after source update. Permanent mappings permit long cache TTLs, but blocking changes need targeted invalidation across L1/L2/edge and a bounded staleness policy (e.g., verified moderation status or short TTL). If a future product adds expiration, cap each cache TTL at remaining lifetime and re-check authoritative expiry. Negative cache entries have different semantics and risk.

- **Stampede:** Multiple requests simultaneously miss an expired key and hammer the DB. Use per-key single-flight/request coalescing (locally and, if justified, distributed lease with expiration), re-check cache after acquiring, bounded waiting and TTL jitter. Don't hold a global lock or wait forever for a cache rebuild.
- **Hot key:** One mapping draws disproportionate traffic. L1/edge replication and request coalescing reduce pressure on a single Redis partition. Hash sharding alone cannot split a single hot key.
- **Cache outage:** Use L1 where safe, fail over to a healthy cache replica, open a circuit breaker, cap DB concurrency/QPS at tested capacity, shed exceeded requests with 503, and warm gradually. Unbounded retries plus all traffic hitting the DB can cause a cascading failure.
- **CDN analytics:** If CDN returns cached redirects without invoking the origin, origin counters undercount. At larger scale use an edge handler that maintains valid cache semantics and reliably emits an event per served redirect before/alongside its response, with bounded latency and explicitly agreed loss behavior. Ordinary static response caching alone is insufficient.

## 9. Reliability and graceful degradation

Deploy application, cache and mapping replicas in independent AZs. Use health checks, connection pooling, resource isolation, bounded timeouts, retry budgets, exponential backoff with jitter, and circuit breakers. For example, a 120 ms p95 E2E target does not allow an arbitrary number of database retries; allocate a dependency budget within it, prefer one fast bounded retry only if time remains, and avoid retry storms.

| Failure | Mechanism | User-visible result / guarantee |
|---|---|---|
| Instance/AZ down | LB health checks; surviving instances/replicas provisioned for failure | Redirects continue within remaining capacity; failover can affect tails briefly. |
| Cache hit on healthy layer | Serve known valid mapping (respect moderation freshness) | Normal 302; no dependency on mapping DB for this request. |
| Cache unavailable | Failover, local hits, bounded DB bypass, circuit breaker | Some slower 302s; shed with 503 rather than overload mapping DB. |
| DB slow/missing | Query deadlines, bounded retries, failover | Cached valid hits can succeed; authoritative not found = 404; failure/unknown = 503. |
| Mapping primary or shard lost | Promote eligible synchronized replica, fence former leader and update router; each shard independently replicated | Existing cached mappings can serve while uncached reads wait/fail; resume after promotion. Preserve acknowledged data for specified failure scope. |
| Analytics queue down | Bounded durable spool, background retries; monitor unbuffered loss | Redirects continue; counts delayed/incomplete within agreed budget if possible. |
| Worker crash or duplicate delivery | Transactional event-ID dedupe and acknowledgement after commit; DLQ/replay | Counts eventually catch up; same event not counted twice within replay policy. |
| Region down | Global health-based routing to pre-provisioned other region, independent cache and replicated mapping/event data | Fail over; only guarantee newly created links if secondary is caught up or zero-loss cross-region policy exists. Unknown reads while lagging return 503 or route to authoritative source if reachable. |

### Durability and regional recovery

Use synchronous durable commits across availability zones for acknowledged mapping writes within the local failure model, with correct failover eligibility and split-brain fencing. Async streaming replication alone cannot support RPO zero for primary failure. Use primary or visibility-confirmed replicas for immediate reads; durable WAL on a standby does not mean it has applied the transaction for read purposes.

A second region requires its own healthy routing, app instances, caches and mapping store. Redis in the failed region is not a recovery plan. Options:

- **Baseline local HA + asynchronous warm regional DR:** explicit proposed regional RPO ≤ 5 minutes, RTO ≤ 15 minutes, verified through drills; accepts a possible loss of recently acknowledged mappings in whole-region disaster and requires product approval because it is weaker than global zero-loss.
- **If zero-loss includes region destruction:** use synchronous cross-region durable quorum/consensus or equivalent verified storage topology, safe failover and adequate fault-domain placement. Accept increased create latency and possible write unavailability when the durability quorum is unreachable; stable existing links may still resolve from valid cached/replicated data. Never claim global RPO zero from an asynchronously replicated region.

This guide sizes the baseline single-region/multi-AZ deployment and flags regional DR as an added cost/decision. Evaluate both against the overall 99.99% objective and geography. An outage in the 15-minute DR target consumes a material fraction of the annual time-based budget. Test backups, point-in-time recovery and region failover regularly. Replicas are not substitutes for recoverable backups.

## 10. Security, observability and trade-offs

### Abuse prevention

- Permit only valid HTTP/HTTPS URLs, enforce size and safe parsing, reject control characters in Location values, and enforce destination policy.
- Apply endpoint-appropriate limits. An illustrative create limit is 100 requests/minute/IP, responding 429 with Retry-After; tune to prevent shared-IP false positives. Redirect must handle viral links and legitimate shared-IP traffic without a blanket low threshold. Multi-dimensional abuse signals, bot protection and distributed rate limiting help.
- Check cheap domain/reputation rules pre-creation; use background scanning and reports for evolving threats, with operational disable/takedown and cache invalidation. If the backend fetches destinations for analysis, isolate it and prevent access to private/internal networks (SSRF controls); redirects alone do not require backend fetching.
- Anonymous API semantics mean click counts are public unless an access model is added. Store and expose only required analytics; avoid sensitive query strings or personal identifiers in logs.
- TLS, least privilege for DB/broker/cache, input validation, safe parameters and operational alerting.

### What to monitor

| Path | Metrics |
|---|---|
| Redirect | Eligible request success, p50/p95/p99 E2E, cache hit rates, 404 vs 503, hot-key skew, blocked/rate-limited requests |
| Database | Query latency, connections, CPU/IOPS, replication/apply lag, commit latency, disk and index growth |
| Analytics | Publish failures, queue age/depth, worker throughput, retry/DLQ rate, dedupe conflicts, count freshness, observed event loss |
| Recovery | Failover duration, observed RPO, time to restore, per-AZ capacity, SLO error budget |

### Key decisions

| Decision | Gain | Cost / when to revisit |
|---|---|---|
| Durable mapping write before success | Correctness and immediate resolution | Commit latency; cross-region zero-loss writes can be slower/unavailable during partitions. |
| Cache-aside, 302 no-store | Low service latency, visibility of served requests | Cache misses; origin load; moderation invalidation. |
| Async analytics | Isolate mutable count workload from redirect | Eventual consistency, broker/worker complexity, explicit loss/dedupe policy. |
| SQL initially | Transactional constraints, familiar operations | Scaled index/maintenance burden; key-value/partitioned storage later if measured bottleneck. |
| Edge hot-key handling later | Lower latency and origin load | Edge click reporting and takedown consistency; added operational complexity. |
| HA capacity and bounded load shedding | Reduced blast radius and failure amplification | Extra infrastructure and some 503s under overload. |
| Fixed-length random Base62 | Compact, easy distribution without centralized allocator | Nonzero collision probability; atomic retries and case sensitivity required. |

## 11. Final walkthrough

Creation validates a destination, generates an eight-character Base62 code, commits a globally unique mapping using a transactional idempotency result, and returns the short URL. Redirects use cache-aside: check local and shared caches, resolve misses from the indexed authoritative store, fill caches and respond with 302 + Location. A bounded event handoff feeds RabbitMQ, where idempotent workers update counts asynchronously. Analytics reads may lag without breaking redirects. Replicas, health-based routing, timeouts and load shedding isolate failures. At the baseline workload we prioritize read optimization and durability; sharding and edge event handling are introduced only when scale and measurements justify them.

## 12. Reusable system design interview framework

1. **Clarify:** Users, functional scope, exclusions, mutability, read/write profile, latency and availability SLOs, correctness, retention, RPO/RTO, security.
2. **Estimate:** Convert daily traffic to QPS, apply peak multipliers, estimate raw storage then indexes/headroom/replicas, size caches and asynchronous workload separately.
3. **High-level design:** Choose minimal components and APIs/data model; separately draw create, read and asynchronous flows.
4. **Deep dive:** Defend storage based on access patterns; address generation, cache hit/miss, concurrency, routing, idempotency, failure isolation and the first quantified bottleneck.
5. **Trade-offs:** State what each decision buys, what it costs and when it changes.
6. **Walkthrough:** Trace one happy path, one miss/error path and one dependency failure. Reconcile all numbers and guarantees with the original scope.

## References

- [RFC 9110 — HTTP Semantics](https://www.rfc-editor.org/rfc/rfc9110.html#section-15.4): redirect status and Location semantics.
- [RFC 9111 — HTTP Caching](https://www.rfc-editor.org/rfc/rfc9111.html): explicit cache directives and cacheability.
- [PostgreSQL — Log-Shipping Standby Servers / Synchronous Replication](https://www.postgresql.org/docs/current/warm-standby.html): durability and standby behavior.
- [Redis — Key eviction](https://redis.io/docs/latest/develop/reference/eviction/): eviction policy and LFU behavior.
- [RabbitMQ — Reliability Guide](https://www.rabbitmq.com/docs/reliability) and [Publisher Confirms / Consumer Acknowledgements](https://www.rabbitmq.com/docs/confirms): confirmed publishing, delivery acknowledgement and redelivery.
