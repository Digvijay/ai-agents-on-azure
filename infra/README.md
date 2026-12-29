# Infrastructure for the Foundry lessons

One Bicep file for lessons [02](../lessons/02-foundry-projects-models/README.md), [06](../lessons/06-foundry-agent-service/README.md) and [10](../lessons/10-foundry-iq/README.md). Check it locally with `az bicep build` before you deploy.

## What it creates

| Resource | Notes |
|---|---|
| Foundry resource (`AIServices`, S0) | System-assigned identity, key authentication disabled |
| One project | Its identity gets Foundry User on the resource |
| Chat deployment | `gpt-5.4-mini`, version `2026-03-17`, retirement 21 September 2027 |
| Embedding deployment | `text-embedding-3-small`, version `1`, retirement 9 February 2028 |
| Role assignment | Foundry User for you (the deploying identity) |
| Search service (optional, `deploySearch = true`) | Foundry IQ (formerly Azure AI Search), Basic tier, with roles for lesson 10. Billed per hour until deleted |

The retirement dates are a snapshot from 28 December 2026. Check the [schedule](https://learn.microsoft.com/azure/foundry/openai/concepts/model-retirement-schedule) first and change the parameters if needed.

## Before you deploy

- You need a role that can create resources **and** assign roles, for example Owner on the resource group, or Contributor plus User Access Administrator.
- Check [quota](https://learn.microsoft.com/azure/foundry/openai/quotas-limits) and [region availability](https://learn.microsoft.com/azure/foundry/foundry-models/concepts/models-sold-directly-by-azure-region-availability) for both models. Free tier subscriptions may have none for `gpt-5.4-mini`.
- Model calls cost money. Set a budget alert on the subscription.

## Deploy

```bash
python scripts/install_azure_cli.py   # dev container only: the Azure CLI is not preinstalled
az login --use-device-code
az group create --name rg-agentlab --location <region>
az deployment group create --resource-group rg-agentlab --name agentlab \
  --parameters infra/main.bicepparam
```

For lesson 10, add `--parameters deploySearch=true` to the last command. Then write the settings to `.env`
(this overwrites an existing `.env`):

```bash
echo "MODEL_PROVIDER=foundry" > .env
az deployment group show --resource-group rg-agentlab --name agentlab \
  --query properties.outputs.envFile.value --output tsv >> .env
```

The file then looks like this:

```
MODEL_PROVIDER=foundry
FOUNDRY_BASE_URL=https://<resource>.openai.azure.com/openai/v1/
FOUNDRY_CHAT_MODEL=gpt-5.4-mini
FOUNDRY_EMBED_MODEL=text-embedding-3-small
FOUNDRY_PROJECT_ENDPOINT=https://<resource>.services.ai.azure.com/api/projects/agentlab-project
AZURE_SEARCH_ENDPOINT=https://<search>.search.windows.net
```

Role assignments can take several minutes to apply. A `401` or `403` right after deployment usually means "wait and retry".

To deploy for a CI identity instead of yourself, pass `principalId=<object id>` and `principalType=ServicePrincipal`.

## Clean up

Deleting the resource group removes everything, including the search service:

```bash
az group delete --name rg-agentlab
```

Deleted Foundry resources are kept for 48 hours (soft delete), which keeps the name reserved. To reuse it sooner, [purge the resource](https://learn.microsoft.com/azure/ai-services/recover-purge-resources).

## Check without deploying

```bash
az bicep build --file infra/main.bicep --stdout
```

## Not included

Private networking, customer-managed keys, Application Insights and your own storage for agents. For production starting points see the [Bicep samples](https://github.com/microsoft-foundry/foundry-samples/tree/main/infrastructure/infrastructure-setup-bicep).
