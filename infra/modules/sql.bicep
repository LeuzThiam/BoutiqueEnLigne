@description('Azure region for the SQL resources')
param location string

@description('Logical SQL Server name')
param serverName string

@description('SQL Server administrator login')
param administratorLogin string

@secure()
@description('SQL Server administrator password')
param administratorPassword string

@description('Serverless databases to create on this server')
param databases array = [
  { name: 'sqldb-catalog-dev', maxSizeGb: 32, capacity: 2 }
  { name: 'sqldb-identity-dev', maxSizeGb: 1, capacity: 1 }
  { name: 'sqldb-ordering-dev', maxSizeGb: 1, capacity: 1 }
]

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: serverName
  location: location
  properties: {
    administratorLogin: administratorLogin
    administratorLoginPassword: administratorPassword
    version: '12.0'
  }
}

// Autorise les services Azure (App Service, Container Apps) à atteindre le serveur ;
// une machine locale a quand même besoin de sa propre règle de pare-feu pour se connecter directement.
resource allowAzureServices 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sqlServer
  name: 'AllowAzureServices'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource sqlDatabases 'Microsoft.Sql/servers/databases@2023-08-01-preview' = [for db in databases: {
  parent: sqlServer
  name: db.name
  location: location
  sku: {
    name: 'GP_S_Gen5_${db.capacity}'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: db.capacity
  }
  properties: {
    maxSizeBytes: db.maxSizeGb * 1024 * 1024 * 1024
    autoPauseDelay: 60
    minCapacity: json('0.5')
  }
}]

output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName
output sqlServerName string = sqlServer.name
