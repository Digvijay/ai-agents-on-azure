# RB-310: Certificate expiry and rotation

Applies when clients report TLS or signature errors.

1. Check the certificate expiry date in Azure Key Vault.
2. Rotate the certificate and keep the old one valid for 24 hours.
3. Confirm that downstream services picked up the new certificate.
