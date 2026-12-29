# Severity matrix

| Severity | Condition | Response |
|---|---|---|
| sev1 | Customers cannot pay or sign in, or a service is down | Page on-call now, update every 15 minutes |
| sev2 | A customer journey is degraded: error rate above 2% or p95 above 1000 ms | Page on-call, update every hour |
| sev3 | Minor or internal impact with a workaround | Handle in working hours |

When two rows fit, choose the more severe one.
