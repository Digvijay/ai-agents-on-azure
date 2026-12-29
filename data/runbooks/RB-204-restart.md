# RB-204: Restarting a service

Restarting drops in-flight requests.

- A restart needs approval from the on-call engineer. No exceptions.
- Never restart the identity service during business hours: it signs out every customer.
- Record the reason in the incident ticket before restarting.
