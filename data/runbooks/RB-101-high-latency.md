# RB-101: High latency or timeouts

Applies to any service when p95 latency is above 1000 ms.

1. Check recent deployments. A change in the last 24 hours is the most likely cause.
2. Check database connection pool saturation. A pool that is too small makes requests queue.
3. If a deployment caused it, roll back that deployment. Do not restart first: a restart hides the symptom and it returns under load.
4. Open a sev2 ticket if customers are affected for more than 10 minutes.
