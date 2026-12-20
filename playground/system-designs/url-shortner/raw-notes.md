A url shortner accepts a long url and returns a short url back to the user and redireects to the long url
- encryptes and encodes the long links in base62 and returns a certain chunk of the link as the short link
- URL is always fixed lenght
- uses all english alphabets (upper and lowercase) and numbers 1-9


The ultimate framework for any question:

Identify if the system is READ HEAVY or WRITE HEAVY.

- Clarify: Ask clarifying questions such as 
a. Are custom links supported? https://www.test.com/custom-link => YES
b. do the links expire or do they live forever? => They live forever
c. should the short links be unique? should the long links be unique?
yes because the short links are the unique identity of the long links => YES
- if unique, how do we avoid collision?: we set a UNIQUE constraint on the shortlink column so that the database handles this constraint. When the constraint is hit, the application code retries by adding a counter to the value and rehashing to fix the problem.
d. out of scopes: so you get what to design for and what not to
- design here does not factor in analytics

- Estimate: Ask questions such as:
a. how many users are we designing for?: 1,000,000 users
b. how many requests per seconds is our system looking to serve? at peak time and at normal time: 1,000,000 during peak time, 200,000 during normal time
- at ratio 1:100 write:reads, at about 10,000writes/sec and 999k reads per sec
- given that: 
Peak total traffic: 1,000,000 Request per second
Normal total traffic: 200k Request per second
URL shorteners are famously read-heavy. Using a standard 100:1 read-to-write ratio, meaning out of every 101 requests, 100 are redirects and 1 is creating a new link— roughly 99% reads, 1%writes:
Peak Writes: 1,000,000 \ 101 ~ 10,000 writes/sec 
Peak Reads: 1,000,000 - 10,000 = 990,000 reads/sec
c. how are redirects going to be handled (301 or 302) => 301 caches the long link, 302 asks our server everytime before redirecting
d. any data retention policies?
e. RTO (Recovery Time Objective): Whats the maximum allowable time for the system to be down before its back online.
- For Redirect, RTO: <1 minutes
- For Analytics, RTO: 15-60 mins
f. RPO (Recovery Point Objective): Whats the  maximum acceptable amount of data loss measured in time? 
- Measured as RPO:0 = Zero data loss is acceptable (meaning syncronous replication across multiple zones before acknowledging a write)
- RPO: 0 for redirect
- RPO: 5-15 mins for analytics
g. Availability: 99.99 => 52 mins per year of downtime


- High level design: design the basic structure of the system [client, server, database]

- Deep dive: explain the decision behind each of our high level design

- Tradeoffs: explain the tradeoffs of each of our design component

- explain the whole system after. Just a run through of what has been designed

-----------------------------------------------------------------------------------------------------------
Functional Requirements: are endpoints needed for this system to work
- /create-link
- /get-link/{short-url}

Non Functional requirement: SLA, SLO, latency, throughput, data loss?
- how fast should the system be?
- The lnks shouldnt collide even as our writes grow
- what data can we afford to lose? None
- do we need analytics for this system (do we track click count, do we track reirects, user location etc)
- abuse prevention: rate limiting per IP or per user or per api key

Data Model: 
id | shortlink | longlink | expiresAt (optional) | createdAt | clickCount (optional)

the url hashes and uses base62 encoding. Never use Bycrypt because they are intentionlly slow. use MD5 or SHA256 instead

fix collision by checking if the short code already exist first before proceeding

------------------------------------------------------------------------------------------------------

High level design:


Deep dive:
Database: relational db such as sqlserver or postgres, index the shortlink column for fast retrieval
Encryption: using salted hash such as bycrypt allows us to have a non deterministic result of the same long link
Caching: for faster reads and database protection, we are going to use a cache such as redis.
- stampede: is a phenomenum where multiple process hit the same cache at once after a sudden expiration or cache miss
<> - ensuring that a single instance rebuilds the state of the cache. we could use locks to allow only one request to  rebuild the state of the cache
Vertical scaling: RAM and CPU
Replication: solves the problem of a single point of failure
- database will be replicated and a secondary copy will be kept and result is streamed between the primary and replica.
- writes go to a single database
Load Balancers: routes the traffic to the approraite server using algorithsm such as round robin, least connections etc
- CDN for serving popular links using geographical/multi region deployment. it sits between the client and the load balancers serving the hottest linlk with redirects before it even gets the the application server


Walkthtough:
- user sends a request to create a short link
- requests hits the server, hashed and sent to the database
- response is cached <short link, long link>
- during a write, if the UNIQUE constrain error is encountered, the app retries by appending a counter/salt and then re-hash 
- response is returned back to the client
- on next request for a long link, the requests goes to the cache first
- the original ulr is returned in the header for seamless redirect and returns 302 redirect status code
- 


Concerns:
- Race conditions: if 2 requests to create the same short link for a url hits at the same time, how we prevent double entries?
My inital design: timed locks, pessimistic locks or optimisitic locks>
Optimized design: Lock are expensive and causes network round trips, instead Use UNIQUE constraint on the shortlink column instead.

- staleness: we may not have staleness becauuse the links do not expire
Current scope: <our design wont suffer from staleness because the links never expire>
If links were to expire, set the TTL of the cache to the expiry date - few seconds so it dosent fetch an expired link from cache

- Single point of failure: Replications
<replicas with load balancers>

- how are requests going to be redirected across the servers
<load balancers uses round robins or  least connections or weighted routing>

- how do I prevent cache stampede
<ensuring that one instance of the process rebuild the cache>
A low contention lock can work here to prevent multiple request askign for the same data during a cache miss at the same time.

- hot key
<we can move several instances of our data into the server itself to free up pressure from the cache with that key>


Self Assessment
1. design didnt handle collision properly: a salt creates different version of the same input but the fixed lenght size of the result may still collide
Fix: use constraint on the short link column so that an error is thrown within the application code and then is handled by adding a hash/counter and retrying again. This should solve the collision issue

- design didnt ask about analytics

- design didnt ask for out of scope or in scope requirements

- design didnt ask about secrity e.g rate limiting

- i picked a SQL database for consistency but a NOSql will also work since there is a 1-1 mapping between the short and long links

- Machine ID + Squence Number for shortening urls creates a better requirement of control of lenght

- didnt explain the reason behind base62 encoding decision: 
Fix: its because it avoid collision by creating up to 56 billion unique values without collision and suitable for short characters

- in your digram, always separate the READ/WRITE path so the interviwer knows and sees the clear path.

- Sharding is also an option but i ommited it because of the numbers. Sharding is genrally great for handling high throughput writes but our
system is ratio 100:1 read and write. The sharding will solve the single node write failure problem. but at our scale which is ~10k/sec,
postgtress can handle this efficienlt and since the 90% of reads are handled by redis, it leaves more rooms for the database to handle the 10% of the reads.

- for hashing, my initial design suggested bycrypt for strenght but they are intentinally slow due to the number of roatations needed and we do not need that. 
Better fix: so MD5 and SHA256 + base62 encoding are better options here
- A common approach is: generate a unique ID (auto-increment/sequence, Snowflake-like, or random 64-bit), then Base62-encode that ID to get the short code. If you do use hash+truncate, explicitly size the code length to make collisions negligibly likely at your scale, and enforce uniqueness with a DB unique constraint + retry.

- Reads scaling: Indexing (on frwuently queried columns), Cache, CDNs and read replicas
- Write scaling: shards with shard keys
- Shard by a value derivable from the request key, e.g., hash(shortCode) % N, or embed a shard/prefix into the generated short code (so routing is O(1) from the code). Use consistent hashing or managed partitioning to reduce rebalancing costs as N changes.

-



-------------------------------------------------------------------------------------------------------------------
1. Handle tracking of the links within the system
Clarify, Estimate, high level, deep dive, tradeoffs

