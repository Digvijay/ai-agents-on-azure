// Microsoft Foundry resource, one project and two small model deployments for this course.
// Deploy into an existing resource group. See README.md in this folder.

targetScope = 'resourceGroup'

@description('Short name used to build resource names. Lowercase letters, numbers and hyphens.')
@minLength(2)
@maxLength(20)
param baseName string = 'agentlab'

@description('Region. Check model availability for your deployment type before changing it.')
param location string = resourceGroup().location

@description('Chat model. Verify it on the model retirement schedule before deploying.')
param chatModelName string = 'gpt-5.4-mini'

@description('Chat model version.')
param chatModelVersion string = '2026-03-17'

@description('Embedding model.')
param embedModelName string = 'text-embedding-3-small'

@description('Embedding model version.')
param embedModelVersion string = '1'

@description('Where requests are processed and how they are billed. All three are pay per token.')
@allowed([
  'GlobalStandard'
  'DataZoneStandard'
  'Standard'
])
param deploymentSku string = 'GlobalStandard'

@description('Chat rate limit in thousands of tokens per minute. Not a spend limit.')
@minValue(1)
param chatCapacity int = 30

@description('Embedding rate limit in thousands of tokens per minute.')
@minValue(1)
param embedCapacity int = 30

@description('Object id of the person or service that will call the models. Defaults to the deployer.')
param principalId string = deployer().objectId

@allowed([
  'User'
  'ServicePrincipal'
  'Group'
])
param principalType string = 'User'

@description('Also create a Foundry IQ search service (formerly Azure AI Search) for lesson 10. It is billed per hour while it exists.')
param deploySearch bool = false

var suffix = uniqueString(resourceGroup().id, baseName)
var accountName = '${baseName}-${suffix}'
var projectName = '${baseName}-project'
var searchName = '${baseName}-search-${suffix}'

// Built-in role definition ids.
var foundryUserRole = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '53ca6127-db72-4b80-b1b0-d745d6d5456d')
var searchServiceContributorRole = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7ca78c08-252a-4471-8644-bb5ff32d4ba0')
var searchIndexDataContributorRole = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '8ebe5a00-799e-43f5-93ac-243d3dce84a7')
var searchIndexDataReaderRole = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '1407120a-92aa-4202-b7e9-c0e197c71c8f')
var cognitiveServicesUserRole = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'a97b65f3-24c7-4388-baec-2e87135dc908')

resource account 'Microsoft.CognitiveServices/accounts@2026-05-01' = {
  name: accountName
  location: location
  kind: 'AIServices'
  sku: {
    name: 'S0'
  }
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    allowProjectManagement: true
    customSubDomainName: accountName
    // Keys grant full access with no role checks, so only Microsoft Entra ID is accepted.
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
  }
}

resource project 'Microsoft.CognitiveServices/accounts/projects@2026-05-01' = {
  parent: account
  name: projectName
  location: location
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    displayName: projectName
    description: 'Azure AI Agent Engineer course'
  }
}

resource chat 'Microsoft.CognitiveServices/accounts/deployments@2026-05-01' = {
  parent: account
  name: chatModelName
  sku: {
    name: deploymentSku
    capacity: chatCapacity
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: chatModelName
      version: chatModelVersion
    }
    versionUpgradeOption: 'OnceNewDefaultVersionAvailable'
  }
  dependsOn: [
    project
  ]
}

resource embedding 'Microsoft.CognitiveServices/accounts/deployments@2026-05-01' = {
  parent: account
  name: embedModelName
  sku: {
    name: deploymentSku
    capacity: embedCapacity
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: embedModelName
      version: embedModelVersion
    }
    versionUpgradeOption: 'OnceNewDefaultVersionAvailable'
  }
  // Deployments on one account must be created one at a time.
  dependsOn: [
    chat
  ]
}

resource callerRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: account
  name: guid(account.id, principalId, foundryUserRole)
  properties: {
    roleDefinitionId: foundryUserRole
    principalId: principalId
    principalType: principalType
  }
}

resource projectRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: account
  name: guid(account.id, project.id, foundryUserRole)
  properties: {
    roleDefinitionId: foundryUserRole
    principalId: project.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource search 'Microsoft.Search/searchServices@2025-05-01' = if (deploySearch) {
  name: searchName
  location: location
  sku: {
    name: 'basic'
  }
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    disableLocalAuth: true
    semanticSearch: 'free'
    replicaCount: 1
    partitionCount: 1
  }
}

resource callerSearchService 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (deploySearch) {
  scope: search
  name: guid(resourceGroup().id, searchName, principalId, searchServiceContributorRole)
  properties: {
    roleDefinitionId: searchServiceContributorRole
    principalId: principalId
    principalType: principalType
  }
}

resource callerSearchData 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (deploySearch) {
  scope: search
  name: guid(resourceGroup().id, searchName, principalId, searchIndexDataContributorRole)
  properties: {
    roleDefinitionId: searchIndexDataContributorRole
    principalId: principalId
    principalType: principalType
  }
}

// Agents in the project query the knowledge base with the project identity.
resource projectSearchData 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (deploySearch) {
  scope: search
  name: guid(resourceGroup().id, searchName, project.id, searchIndexDataReaderRole)
  properties: {
    roleDefinitionId: searchIndexDataReaderRole
    principalId: project.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// The knowledge base calls the model with the search service identity.
resource searchModelAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (deploySearch) {
  scope: account
  name: guid(account.id, searchName, cognitiveServicesUserRole)
  properties: {
    roleDefinitionId: cognitiveServicesUserRole
    principalId: deploySearch ? search!.identity.principalId : ''
    principalType: 'ServicePrincipal'
  }
}

output FOUNDRY_BASE_URL string = 'https://${accountName}.openai.azure.com/openai/v1/'
output FOUNDRY_CHAT_MODEL string = chat.name
output FOUNDRY_EMBED_MODEL string = embedding.name
output FOUNDRY_PROJECT_ENDPOINT string = 'https://${accountName}.services.ai.azure.com/api/projects/${projectName}'
output AZURE_SEARCH_ENDPOINT string = deploySearch ? 'https://${searchName}.search.windows.net' : ''

// The CLI changes the letter case of output names, so this one is ready to append to .env.
output envFile string = join([
  'FOUNDRY_BASE_URL=https://${accountName}.openai.azure.com/openai/v1/'
  'FOUNDRY_CHAT_MODEL=${chat.name}'
  'FOUNDRY_EMBED_MODEL=${embedding.name}'
  'FOUNDRY_PROJECT_ENDPOINT=https://${accountName}.services.ai.azure.com/api/projects/${projectName}'
  'AZURE_SEARCH_ENDPOINT=${deploySearch ? 'https://${searchName}.search.windows.net' : ''}'
], '\n')
