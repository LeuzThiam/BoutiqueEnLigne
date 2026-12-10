@description('Azure region for the Key Vault')
param location string

@description('Key Vault name (globally unique)')
param keyVaultName string

@secure()
@description('Shared JWT signing key, stored as secret Jwt--SecretKey')
param jwtSecretKey string

@secure()
@description('Catalog.Api connection string, stored as secret ConnectionStrings--DefaultConnection')
param catalogConnectionString string

@secure()
@description('Identity.Api connection string, stored as secret ConnectionStrings--Identity')
param identityConnectionString string

@secure()
@description('Ordering.Api connection string, stored as secret ConnectionStrings--Ordering')
param orderingConnectionString string

@secure()
@description('Clé partagée protégeant les endpoints internes de stock (Catalog.Api / Ordering.Api), stored as secret Internal--ApiKey')
param internalApiKey string

// Modèle d'autorisation RBAC : personne (même pas celui qui déploie) n'a d'accès
// au plan de données par défaut. L'accès est accordé séparément via des attributions
// de rôle sur ce vault (voir main.bicep), pas via l'ancien modèle de politiques d'accès.
resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: keyVaultName
  location: location
  properties: {
    sku: {
      family: 'A'
      name: 'standard'
    }
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
  }
}

resource jwtSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'Jwt--SecretKey'
  properties: {
    value: jwtSecretKey
  }
}

resource catalogConnSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'ConnectionStrings--DefaultConnection'
  properties: {
    value: catalogConnectionString
  }
}

resource identityConnSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'ConnectionStrings--Identity'
  properties: {
    value: identityConnectionString
  }
}

resource orderingConnSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'ConnectionStrings--Ordering'
  properties: {
    value: orderingConnectionString
  }
}

resource internalApiKeySecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'Internal--ApiKey'
  properties: {
    value: internalApiKey
  }
}

output keyVaultName string = keyVault.name
output keyVaultUri string = keyVault.properties.vaultUri
