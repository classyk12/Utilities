# URL Shortener — Personal System Design Interview Review

**Interview:** systemsdesignschool.io, 12–19 December 2026  
**Purpose:** Private working notes for improving future interviews. The companion repository guide is a corrected design, not a transcript or a claim that I independently produced every improvement during the interview.

## 1. Overall assessment

My strongest area was recognizing practical backend engineering patterns: read-heavy workloads, cache-aside, asynchronous processing, uniqueness constraints, retries, and failure isolation. My weakest area was turning those instincts into a complete, mathematically consistent design with explicit guarantees.

**The main lesson:** Naming a pattern is not the same as demonstrating that it satisfies the requirement. I need to explain the mechanism, its failure mode, and the numbers that justify it.

| Interview section | Criteria met | Assessment |
|---|---:|---|
| Problem exploration / scoping | 3/4 | Strong requirements discovery; imprecise reliability vocabulary and SLOs |
| High-level design | 3/4 | Good conceptual flow; weak diagram, storage justification and initial shard routing |
| End-to-end design | 2/4 | Practical failure patterns and schemas; incomplete API/redirect trace |
| Scaling | 4/5 | Good cache, hot-key and partitioning instincts; incomplete regional/shard failure plan |
| Capacity planning | 3/5 | Corrected traffic and raw storage estimates; inconsistent final infrastructure model |

These are counts of the interviewer's checked criteria (15 of 22), **not an official weighted score or a hiring-level verdict**. The supplied exercises were labeled Junior. The technical breadth is encouraging, but the missing precision matters especially when targeting senior backend/.NET roles.

## 2. What I aced / demonstrated convincingly

### Strong independently demonstrated decisions

- **Requirements discovery:** Asked about custom aliases, expiration, global uniqueness and exclusions before designing. Clearly prioritized link creation, redirects and basic click-count analytics.
- **MVP reasoning:** Excluded accounts, user-driven lifecycle controls and advanced analytics because they were not needed for the core value.
- **Workload recognition:** Identified the 100:1 read-to-write ratio and treated the redirect path as the dominant path.
- **Data modeling:** Separated immutable URL mappings from mutable click counters; proposed a unique database constraint as the final arbiter of short-code uniqueness.
- **Decoupling:** Used RabbitMQ and a worker to avoid synchronously incrementing analytics on every redirect. This is aligned with my real backend experience in asynchronous messaging and resilient flows.
- **Resilience vocabulary and patterns:** Named bounded retries, exponential backoff with jitter, circuit breakers, replica failover, staging/retry mechanisms and DLQs.
- **Caching instincts:** Identified hot keys, stampedes, per-key request coalescing, TTL jitter, in-process caching and edge caching.
- **Trade-offs:** Recognized that async analytics improves redirect latency at the cost of delayed counts, and that caching trades freshness and visibility for latency and load reduction.

### Demonstrated, but with important qualifications

- I described cache hit **and miss** correctly during the high-level design discussion, including cache population. I omitted the miss path when asked again in the end-to-end section. This was a completeness/repetition issue, not an absence of cache-aside knowledge.
- I proposed a workable hash-based partitioning key (short code) during scaling, after an earlier record-count/range shard strategy that could not route requests directly. The improved answer does not erase the initial weakness.
- I ultimately obtained the correct average QPS and raw mapping storage after prompts. I should be able to reach the same answer without repeated correction.
- I recognized eventual consistency for analytics; immediate redirect after creation still needed a clearly stated read-your-writes guarantee.
- I suggested idempotency keys for create requests and click events, but did not demonstrate the atomic transaction that prevents double counting.
- I identified replication as a reliability mechanism, but my original asynchronous replication was inconsistent with zero acknowledged mapping loss.

## 3. Gaps by interview stage

| Stage | Specific gap evidenced by feedback | Stronger answer next time |
|---|---|---|
| Scoping | Confused RPO (loss) with RTO (restore time); latency lacked a percentile; did not restate collision freedom | State separate SLOs and per-data-class RPO/RTO, plus a global uniqueness guarantee. |
| High-level | Cache drawn at gateway instead of application; queue and worker not drawn; CDN unclear | Draw write, redirect hit/miss and asynchronous paths separately, including their store ownership. |
| High-level | SQL choice overly based on relational structure; record-count shard key cannot be derived from redirect | Start with exact-key access pattern, volume and consistency. Explain SQL vs key-value store and how hash(shortCode) routes to its owner. |
| High-level | Called hash/encoding encryption; mixed hash/truncation, salt and uniqueness | Select one generation algorithm, calculate namespace, enforce uniqueness atomically and handle collisions. |
| End-to-end | Said “create” instead of POST; API error handling incomplete | POST /api/links with 201, GET /{code} with 302 + Location; 400, 403, 404, 409, 429, 503 where relevant. |
| End-to-end | Cache-hit-only trace; did not repeat DB miss/cache-fill path | Explicitly trace cache hit, miss, nonexistent code, dependency timeout and event enqueue failure. |
| End-to-end | Existing link with no analytics was treated as 404 | Return clickCount: 0 for an existing unclicked link; reserve 404 for missing mapping. |
| End-to-end | Duplicate prevention mentioned but not explained | Stable create idempotency key; unique eventId and atomic dedupe + counter update before acknowledging. |
| Scaling | Listed several likely bottlenecks instead of selecting one using capacity | At 5.8k peak redirects, a 90% hit ratio implies ~579 DB lookups/sec, versus ~5.8k if cache fails. Treat DB miss-path capacity/IOPS as a first hypothesis and validate with tests. |
| Scaling | Confused TTL, eviction and invalidation | TTL = expiry; eviction = capacity pressure (e.g., LFU); invalidation = remove/update stale data. |
| Scaling | Cache fallback treated as unlimited; shard and regional outage assumed Redis could rescue all reads | Limit DB fallback to measured safe capacity. Replicate shards, implement failover routing, and prepare separate cross-region infrastructure. |
| Scaling | Changed availability from 99.99% to 99.9%, p99 to 500ms without explicitly renegotiating | Keep the agreed SLO throughout; distinguish normal-operation E2E latency from degraded behavior. |
| Capacity | Incorrect seconds/day and mid-answer unit drift; 69,000/s does not match 100M/day | Write 86,400 seconds/day, calculate with units, use one set of values across the diagram and explanation. |
| Capacity | 500 MB/day and 182.5 GB/year were misstated before correction | Recompute from raw bytes, then sanity-check yearly and 5-year totals. |
| Capacity | Confused 6 instances with 16; claimed doubling was N+2; RF=3 and 40% headroom did not reconcile | Ceiling(5,787/1,000) = 6; 2× = 12. 912.5 GB × 1.4 × 3 = 3,832.5 GB before rounding physical allocation. |
| Capacity | Logical shards and physical replicas mixed | Nine 150 GB logical shards with 3 copies require 27 shard copies and 4.05 TB allocated; this is an illustrative future sharded placement, not necessary at baseline. |

## 4. Technical corrections to my supplementary notes

| Earlier idea | Corrected understanding |
|---|---|
| Base62 encrypts the URL | Base62 is encoding, not encryption. SHA-256 hashes; neither produces a reversible short URL mapping without storage. |
| Alphabet uses letters and 1–9 | Standard Base62 uses 26 lowercase + 26 uppercase + digits 0–9 (62 symbols). Specify a case-sensitive code policy. |
| 56 billion codes means no collisions | 62^6 = 56,800,235,584 possibilities. Random/hash-truncated candidates can still collide long before exhaustion. A unique constraint or an injective ID encoding enforces uniqueness. |
| Hash long URLs, then use bcrypt for strength | Password hashing is intentionally expensive and unnecessary. Choose a secure random fixed-length code or a globally unique ID encoded as Base62. If using hash-and-truncate, SHA-256 plus collision retries; do not rely on MD5 as a security mechanism. |
| Check if code exists before insert | Check-then-insert races; insert with a unique constraint and retry only on short-code conflict. |
| Same long URL must have the same short URL | Not required here. Multiple short links may target the same URL. Global uniqueness applies to the short code, not necessarily the destination. |
| 301 caches; 302 always reaches my server | 301 may be cached heuristically; 302 may also be cached under explicit caching rules. Use 302 + Cache-Control: no-store for baseline analytics. Edge-served redirects need edge events. |
| Immutable links never suffer staleness | Normal destination mappings are immutable, but negative cache entries, moderation/takedowns and stale replicas can still cause wrong behavior. |
| Replication prevents all data loss and fixes outage | Async replication can lose acknowledged writes. Synchronous durable commits protect against specified failures; failover needs fencing and routing. Backups protect against corruption/disaster; replicas alone do not. |
| Time or record-count range sharding solves reads | A redirect only supplies the short code; the relevant partition must be derivable from it without a fan-out query. |
| Queue creation requests whenever writes spike | Creation must be durable before success. If genuinely asynchronous, change the contract to 202/polling; otherwise bound concurrency, backpressure and reject overflow. |
| RPO=0 for redirect | RPO pertains to the underlying mapping data, not the HTTP action itself. Redirect recovery has an RTO. |
| A 100:1 read-heavy workload has negligible writes | The mapping store sees relatively few creates, but click counting may generate an analytics write for every redirect. Scale these paths independently. |
| All 302 redirects always count as actual visits | The metric is successful redirect requests, not unique users or confirmed visits to destination. Caching, bots and retries affect what is measured. |

## 5. Correct capacity numbers at a glance

Interview workload (not the separate 1M-RPS exercise):

- 1M creates/day ÷ 86,400 ≈ 11.57 writes/s; 3× ≈ 34.72 (round target to 36).
- 100M redirects/day ÷ 86,400 ≈ 1,157.41 reads/s; 5× ≈ 5,787 reads/s.
- Mapping data: 1M × 500 B = 500 MB/day = 182.5 GB/year = 912.5 GB for five years; 1.825B records.
- With 40% additional allowance for indexes/headroom, 1.2775 TB logical; three copies = 3.8325 TB physical. This excludes other stores, backups, separate DR replicas and logs.
- With 1,000 tested safe QPS per redirect instance, six baseline; twelve with 2× HA across three AZs (four per AZ; eight remain after one AZ failure).
- 90% Redis/local cache hit rate (assumed): ~579 DB lookups/sec at peak; 100% miss rate: ~5,787/sec. Not safe to assume the DB can absorb that increase.
- A 5-year horizon is a sizing period, not a deletion policy for permanent links. Growth continues in year six.

The companion repository guide includes the full derivation, including the alternative workload and separate analytics budget.

## 6. Reusable interview framework (my working checklist)

Use **Clarify → Estimate → Design → Deep Dive → Trade-offs → Walkthrough**.

### Clarify
- [ ] Who are the users? What are the top 2–3 user-visible actions?
- [ ] What is explicitly in/out of scope? Which data is mutable? Who may access it?
- [ ] Read-heavy, write-heavy or mixed? Does an asynchronous side effect change the workload?
- [ ] Confirm traffic, peak factor, retention and object size.
- [ ] Define SLOs (percentile + time boundary + success rate), correctness, abuse, RPO and RTO separately.

### Estimate
- [ ] Day = 86,400 seconds. Calculate averages before peaks.
- [ ] Derive raw storage and distinguish logical from physical copies.
- [ ] Apply cache hit ratio, amplification, queue volume, hot-spot assumptions.
- [ ] Estimate per-instance capacity with a measured/assumed safe limit; ceiling and AZ failure.
- [ ] Sanity-check units and use the same numbers in the rest of the design.

### Design
- [ ] APIs: method, path, fields, status codes and idempotency.
- [ ] Data: keys, access patterns, constraints and consistency.
- [ ] Draw arrows for separate write/read/async paths; label every store owner.
- [ ] Explain why each component exists. Do not add components solely because they are common.

### Deep dive
- [ ] Trace happy path and miss/not-found path.
- [ ] Pick one likely first bottleneck with numbers; validate rather than assert.
- [ ] Specify cache key, TTL, eviction, invalidation, hot key and stampede.
- [ ] Define how requests reach a shard and how each shard is replicated.
- [ ] Identify each dependency failure, user-visible outcome, retry budget and failover plan.
- [ ] Explain exactly how idempotency works across crashes/retries.

### Trade-offs and recap
- [ ] For each design decision: gain, cost, alternatives and when to revisit.
- [ ] Confirm original SLOs/guarantees and note unresolved assumptions.
- [ ] End with a concise full-system walkthrough.

## 7. Action plan before the next mock interview

| Priority | Drill | Exit criterion |
|---|---|---|
| P0 | Capacity arithmetic (15 min, repeat on 3 different workloads) | Derive QPS, storage, replicas and servers without a single inconsistent unit or unexplained multiplier. |
| P0 | Reliability table (15 min) | Say RPO vs RTO correctly and trace cache, primary, shard, AZ and region failures with explicit user outcomes. |
| P0 | 90-second request path (repeat 3x) | Explain create, redirect hit/miss and analytics dedupe from input to output without prompts. |
| P1 | ID generation and sharding (20 min) | Explain fixed-length Base62, namespace, atomic collisions, shard routing, expansion and hot keys. |
| P1 | API contract and cache policy (15 min) | Explain 201/302/404/429/503; no-store vs edge caching; zero-count analytics. |
| P1 | Redraw HLD from memory (10 min) | Diagram matches narration; independent write/read/async paths and failover routes visible. |
| P2 | Timed senior-level mock | State one quantified bottleneck, defend the design, and independently reconcile all assumptions. |

Do not memorize a specific URL shortener architecture. Rehearse **methodical reasoning** and apply it to a new problem (e.g., a rate limiter, notification system, or event-driven payment service). My payments and telemetry background gives me credible production examples; the next step is explaining the same maturity under time pressure.

## 8. Source and scope

Based on all five supplied AI interview sessions (scoping, HLD, end-to-end, scaling, capacity planning) and my later unordered notes. The corrections and suggested solutions are study guidance, not claims about what I answered unprompted. See the companion repository guide for technical references and an improved architecture.
