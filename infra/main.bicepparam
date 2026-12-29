using './main.bicep'

param baseName = 'agentlab'

// Check both models on the retirement schedule before every new deployment:
// https://learn.microsoft.com/azure/foundry/openai/concepts/model-retirement-schedule
param chatModelName = 'gpt-5.4-mini'
param chatModelVersion = '2026-03-17'
param embedModelName = 'text-embedding-3-small'
param embedModelVersion = '1'

param deploymentSku = 'GlobalStandard'
param chatCapacity = 30
param embedCapacity = 30

// Set to true for lesson 10. A search service is billed per hour until you delete it.
param deploySearch = false
