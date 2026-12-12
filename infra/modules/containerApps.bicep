@description('Azure region for the Container Apps resources')
param location string

@description('Container Apps Environment name')
param environmentName string

@description('GitHub username that owns the private GHCR packages')
param ghcrUsername string

@secure()
@description('GitHub PAT with read:packages scope, used to pull private GHCR images')
param ghcrPat string

@secure()
@description('Shared JWT signing key')
param jwtSecretKey string

@secure()
@description('Identity.Api connection string')
param identityConnectionString string

@secure()
@description('Ordering.Api connection string')
param orderingConnectionString string

@description('Base URL Ordering.Api uses to call Catalog.Api')
param catalogApiUrl string

@secure()
@description('Clé partagée protégeant les endpoints internes de stock de Catalog.Api (Issue #62) — même valeur que Internal__ApiKey côté Catalog.Api (appService.bicep)')
param internalApiKey string

@description('Adresse Gmail utilisee comme expediteur/compte SMTP pour les emails de confirmation Identity.Api')
param smtpUsername string

@secure()
@description('Mot de passe d\'application Gmail (pas le vrai mot de passe du compte) pour le SMTP')
param smtpPassword string

@description('Nom du workspace Log Analytics déjà existant à réutiliser (auto-créé par Azure lors de la première création CLI du Container Apps Environment). Laisser vide pour en créer un nouveau.')
param existingLogAnalyticsWorkspaceName string = ''

// Les Container Apps Environments ont OBLIGATOIREMENT besoin d'un workspace Log
// Analytics pour leurs logs (contrairement à Application Insights pour App Service,
// qui est optionnel). Un déploiement `az containerapp env create` sans workspace
// explicite en auto-crée un avec un nom généré — ici on le réutilise plutôt que
// d'en créer un deuxième en double.
resource existingLogAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' existing = if (!empty(existingLogAnalyticsWorkspaceName)) {
  name: existingLogAnalyticsWorkspaceName
}

resource newLogAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = if (empty(existingLogAnalyticsWorkspaceName)) {
  name: 'log-${environmentName}'
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
  }
}

// L'analyseur Bicep ne peut pas prouver que les deux conditions `if` ci-dessus
// (basées sur le même paramètre) sont mutuellement exclusives, donc il
// signale ces accès comme potentiellement null (BCP318/BCP422) — faux positifs.
#disable-next-line BCP318 BCP422
var logAnalyticsCustomerId = empty(existingLogAnalyticsWorkspaceName) ? newLogAnalytics.properties.customerId : existingLogAnalytics.properties.customerId
#disable-next-line BCP318 BCP422
var logAnalyticsSharedKey = empty(existingLogAnalyticsWorkspaceName) ? newLogAnalytics.listKeys().primarySharedKey : existingLogAnalytics.listKeys().primarySharedKey

resource containerAppEnv 'Microsoft.App/managedEnvironments@2023-11-02-preview' = {
  name: environmentName
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalyticsCustomerId
        sharedKey: logAnalyticsSharedKey
      }
    }
  }
}

// Les Container Apps ne supportent pas la syntaxe @Microsoft.KeyVault() des
// app settings (spécifique à App Service) ; les secrets sont donc passés comme
// valeurs sécurisées simples au moment du déploiement et stockés comme secrets
// natifs du Container App à la place.
resource identityApp 'Microsoft.App/containerApps@2023-11-02-preview' = {
  name: 'ca-boutiqueenligne-identity-dev'
  location: location
  properties: {
    managedEnvironmentId: containerAppEnv.id
    configuration: {
      ingress: {
        external: true
        targetPort: 8080
      }
      registries: [
        {
          server: 'ghcr.io'
          username: ghcrUsername
          passwordSecretRef: 'ghcr-pat'
        }
      ]
      secrets: [
        { name: 'ghcr-pat', value: ghcrPat }
        { name: 'jwt-secret-key', value: jwtSecretKey }
        { name: 'default-connection', value: identityConnectionString }
        { name: 'smtp-password', value: smtpPassword }
      ]
    }
    template: {
      containers: [
        {
          name: 'identity-api'
          image: 'ghcr.io/leuzthiam/boutiqueenligne-identity-api:latest'
          env: [
            { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
            { name: 'Jwt__SecretKey', secretRef: 'jwt-secret-key' }
            { name: 'ConnectionStrings__DefaultConnection', secretRef: 'default-connection' }
            // Reference en avant vers gatewayApp (declare plus bas dans ce fichier) - valide en
            // Bicep, qui construit le graphe de dependances a partir des references symboliques,
            // pas de l'ordre d'ecriture. Sans ca, les liens de confirmation d'email pointeraient
            // vers localhost (valeur par defaut cote code), inutilisables par un vrai utilisateur.
            { name: 'PublicBaseUrl', value: 'https://${gatewayApp.properties.configuration.ingress.fqdn}' }
            { name: 'Smtp__Host', value: 'smtp.gmail.com' }
            { name: 'Smtp__Port', value: '587' }
            { name: 'Smtp__UseSsl', value: 'true' }
            { name: 'Smtp__Username', value: smtpUsername }
            { name: 'Smtp__Password', secretRef: 'smtp-password' }
            { name: 'Smtp__FromAddress', value: smtpUsername }
            { name: 'Smtp__FromName', value: 'BoutiqueEnLigne' }
          ]
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
}

resource orderingApp 'Microsoft.App/containerApps@2023-11-02-preview' = {
  name: 'ca-boutiqueenligne-ordering-dev'
  location: location
  properties: {
    managedEnvironmentId: containerAppEnv.id
    configuration: {
      ingress: {
        external: true
        targetPort: 8080
      }
      registries: [
        {
          server: 'ghcr.io'
          username: ghcrUsername
          passwordSecretRef: 'ghcr-pat'
        }
      ]
      secrets: [
        { name: 'ghcr-pat', value: ghcrPat }
        { name: 'jwt-secret-key', value: jwtSecretKey }
        { name: 'default-connection', value: orderingConnectionString }
        { name: 'internal-api-key', value: internalApiKey }
        { name: 'smtp-password', value: smtpPassword }
      ]
    }
    template: {
      containers: [
        {
          name: 'ordering-api'
          image: 'ghcr.io/leuzthiam/boutiqueenligne-ordering-api:latest'
          env: [
            { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
            { name: 'Jwt__SecretKey', secretRef: 'jwt-secret-key' }
            { name: 'ConnectionStrings__DefaultConnection', secretRef: 'default-connection' }
            { name: 'Services__CatalogApi', value: catalogApiUrl }
            { name: 'Internal__ApiKey', secretRef: 'internal-api-key' }
            { name: 'Smtp__Host', value: 'smtp.gmail.com' }
            { name: 'Smtp__Port', value: '587' }
            { name: 'Smtp__UseSsl', value: 'true' }
            { name: 'Smtp__Username', value: smtpUsername }
            { name: 'Smtp__Password', secretRef: 'smtp-password' }
            { name: 'Smtp__FromAddress', value: smtpUsername }
            { name: 'Smtp__FromName', value: 'BoutiqueEnLigne' }
          ]
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
}

// Gateway n'a pas de secret propre : son routage vers les 3 API est codé en dur
// (URLs HTTPS publiques) dans ocelot.Production.json, pas dans des variables
// d'environnement - rien de sensible a y mettre.
resource gatewayApp 'Microsoft.App/containerApps@2023-11-02-preview' = {
  name: 'ca-boutiqueenligne-gateway-dev'
  location: location
  properties: {
    managedEnvironmentId: containerAppEnv.id
    configuration: {
      ingress: {
        external: true
        targetPort: 8080
      }
      registries: [
        {
          server: 'ghcr.io'
          username: ghcrUsername
          passwordSecretRef: 'ghcr-pat'
        }
      ]
      secrets: [
        { name: 'ghcr-pat', value: ghcrPat }
      ]
    }
    template: {
      containers: [
        {
          name: 'gateway'
          image: 'ghcr.io/leuzthiam/boutiqueenligne-gateway:latest'
          env: [
            { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
          ]
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
}

// Ecommerce.Web ne parle jamais directement aux API - uniquement via Gateway,
// dont l'URL n'est connue qu'une fois celui-ci cree (d'ou la dependance directe
// sur gatewayApp ci-dessous).
resource webApp 'Microsoft.App/containerApps@2023-11-02-preview' = {
  name: 'ca-boutiqueenligne-web-dev'
  location: location
  properties: {
    managedEnvironmentId: containerAppEnv.id
    configuration: {
      ingress: {
        external: true
        targetPort: 8080
      }
      registries: [
        {
          server: 'ghcr.io'
          username: ghcrUsername
          passwordSecretRef: 'ghcr-pat'
        }
      ]
      secrets: [
        { name: 'ghcr-pat', value: ghcrPat }
      ]
    }
    template: {
      containers: [
        {
          name: 'web'
          image: 'ghcr.io/leuzthiam/boutiqueenligne-web:latest'
          env: [
            { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
            { name: 'Gateway__BaseUrl', value: 'https://${gatewayApp.properties.configuration.ingress.fqdn}' }
          ]
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
}

output identityAppFqdn string = identityApp.properties.configuration.ingress.fqdn
output orderingAppFqdn string = orderingApp.properties.configuration.ingress.fqdn
output gatewayAppFqdn string = gatewayApp.properties.configuration.ingress.fqdn
output webAppFqdn string = webApp.properties.configuration.ingress.fqdn
