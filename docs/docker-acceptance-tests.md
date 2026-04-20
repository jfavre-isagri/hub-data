# Tests d'acceptance reels avec Docker

Ce document explique comment executer les tests d'acceptance contre l'infrastructure Docker complete (API + MongoDB + MinIO + Keycloak + Vault).

## Prerequis

- Docker Desktop (ou equivalent) actif
- Ports libres: 8080, 8081, 27017, 9000, 9001, 8200
- .NET SDK 8.0

## Lancement rapide

Depuis la racine du repo:

1. Lancer le script PowerShell:

   ./tests/run-docker-acceptance.ps1

2. Le script:
   - demarre la stack Docker via docker compose
   - attend la readiness API
   - execute les tests avec le filtre Category=DockerAcceptance
   - stoppe la stack (sauf option KeepUp)

## Garder les containers en vie

./tests/run-docker-acceptance.ps1 -KeepUp

## Lancer seulement les tests (si la stack est deja up)

- dotnet test .\tests\HubData.Api.Tests\HubData.Api.Tests.csproj --filter "Category=DockerAcceptance"

## Variables d'environnement optionnelles

- HUBDATA_DOCKER_BASE_URL (defaut: http://localhost:8080)
- HUBDATA_KEYCLOAK_BASE_URL (defaut: http://localhost:8081)
- HUBDATA_KEYCLOAK_REALM (defaut: hub-data)
- HUBDATA_BOOTSTRAP_CLIENT_ID (defaut: cogi-isagr-service)
- HUBDATA_BOOTSTRAP_CLIENT_SECRET (defaut: change-me)

## Flux couvert par les tests DockerAcceptance

- Verification health live/ready
- Authentification Keycloak en client_credentials (client bootstrap)
- Creation utilisateur tenant via API identity
- Emission token password et token technique tenant
- Upload ressource dans MinIO via API
- Creation grant d'acces
- Download anonyme via URL de grant
- Verification du caractere one-shot du grant
- Suppression ressource
