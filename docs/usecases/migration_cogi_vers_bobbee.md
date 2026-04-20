# UseCase : Migration COGI vers Bobbee

## 1. Vue d'ensemble

**Objectif** : Permettre à l'outil COGI de migrer des ressources et des données utilisateur vers la plateforme Bobbee via le Hub Data.

**Description** : Ce UseCase décrit le processus complet de migration d'un utilisateur et de ses ressources depuis COGI vers Bobbee, en passant par le Hub Data comme point d'échange centralisé et sécurisé.

---

## 2. Acteurs

| Acteur | Rôle | Description |
|--------|------|-------------|
| **COGI / Outil de Migration** | Initiateur | Responsable de la génération et de l'envoi des données de migration |
| **Hub Data** | Médiateur | Plateforme centrale assurant l'authentification, le stockage et l'accès aux ressources |
| **Storage Objet Hub Data** | Système de Stockage | Système de stockage objet sécurisé pour les fichiers d'import/export |
| **IDP Hub Data** | Provider d'Identité | Fournisseur d'identité interne du Hub Data, génère les tokens JWT |
| **IDP Bobbee** | Provider d'Identité | Fournisseur d'identité externe de Bobbee |
| **API Bobbee** | Système Cible | Système de destination recevant et intégrant les données migrées |

---

## 3. Pré-conditions

- ✓ L'outil COGI est enregistré auprès du Hub Data et possède des credentials (`client_id` / `client_secret`)
- ✓ L'utilisateur à migrer n'existe pas encore dans Bobbee
- ✓ Bobbee est enregistré auprès du Hub Data avec des credentials valides
- ✓ Les IDP Hub Data et Bobbee sont opérationnels
- ✓ Le Storage Objet du Hub Data est accessible et configuré
- ✓ La connectivité réseau entre tous les systèmes est établie

---

## 4. Flux Principal

### Phase 1 : Gestion des Utilisateurs

#### 1.1 - Signup (Création de l'utilisateur dans Hub Data)
```
COGI → Hub Data → IDP Hub Data
```
- **Action** : COGI envoie une demande de signup (création utilisateur)
- **Traitement** : Hub Data transmet la requête à l'IDP Hub Data
- **Résultat** : Création du profil utilisateur dans IDP Hub Data
- **Réponse** : Hub Data confirme le succès de la création

#### 1.2 - Signin (Authentification de l'utilisateur)
```
COGI → Hub Data → IDP Hub Data
```
- **Action** : COGI demande l'authentification de l'utilisateur
- **Traitement** : Hub Data vérifie les identifiants auprès de l'IDP Hub Data
- **Résultat** : Génération d'un token JWT utilisateur
- **Réponse** : Hub Data retourne le token JWT à COGI

---

### Phase 2 : Préparation et Upload des Données

#### 2.1 - Génération de l'Export
```
COGI (traitement local)
```
- **Action** : COGI génère localement l'objet à exporter (fichier de migration)
- **Format** : Structure de données standardisée contenant l'utilisateur et ses ressources
- **Sortie** : Fichier prêt pour l'upload

#### 2.2 - Authentification Technique (Client Credentials)
```
COGI → Hub Data → IDP Hub Data
```
- **Action** : COGI demande un token technique via le flux client_credentials
- **Traitement** : Hub Data délègue l'authentification à l'IDP Hub Data
- **Résultat** : Génération d'un token JWT technique pour COGI
- **Réponse** : Hub Data retourne le token JWT technique

#### 2.3 - Demande d'URL Sécurisée pour Upload
```
COGI → Hub Data
```
- **Action** : COGI demande une URL sécurisée de push (upload)
- **Paramètres** : Token JWT technique en authentification
- **Réponse** : Hub Data retourne :
  - Un `resourceId` unique
  - Une URL de push sécurisée et temporaire

#### 2.4 - Upload du Fichier d'Import
```
COGI → Storage Objet Hub Data
```
- **Action** : COGI pousse le fichier d'import via l'URL sécurisée
- **Transport** : Upload direct au Storage Objet
- **Sécurité** : URL pré-signée et limitée dans le temps
- **Réponse** : Confirmation de l'upload réussi

---

### Phase 3 : Initiation de la Migration chez Bobbee

#### 3.1 - Authentification Bobbee
```
COGI → IDP Bobbee
```
- **Action** : COGI obtient un token Bobbee via client_credentials
- **Paramètres** : Credentials Bobbee de COGI
- **Réponse** : Token JWT Bobbee valide

#### 3.2 - Déclenchement de l'Import
```
COGI → API Bobbee
```
- **Action** : COGI envoie une commande d'import avec le `resourceId` du Hub Data
- **Mode** : Asynchrone (Bobbee traite en arrière-plan)
- **Paramètres** : 
  - `resourceId` : Identifiant unique de la ressource dans Hub Data
  - Token JWT Bobbee
- **Réponse** : Bobbee retourne un accusé de réception

---

### Phase 4 : Récupération et Import des Données (Bobbee)

#### 4.1 - Authentification Bobbee auprès du Hub Data
```
API Bobbee → Hub Data → IDP Hub Data
```
- **Action** : Bobbee demande un token technique pour accéder au Hub Data
- **Traitement** : Hub Data délègue l'authentification à l'IDP Hub Data
- **Paramètres** : Credentials Bobbee
- **Réponse** : Hub Data retourne un token JWT Bobbee valide

#### 4.2 - Demande d'URL d'Accès Sécurisée
```
API Bobbee → Hub Data
```
- **Action** : Bobbee demande une URL d'accès pour télécharger la ressource
- **Paramètres** : `resourceId` + token JWT Bobbee
- **Réponse** : Hub Data génère et retourne une URL d'accès temporaire

#### 4.3 - Téléchargement du Fichier
```
API Bobbee → Storage Objet Hub Data
```
- **Action** : Bobbee télécharge le fichier d'import
- **Transport** : Via l'URL d'accès sécurisée (pré-signée)
- **Réponse** : Réception complète du fichier

#### 4.4 - Traitement Asynchrone
```
API Bobbee (traitement local)
```
- **Action** : Bobbee traite le fichier d'import en arrière-plan
- **Opérations** :
  - Validation du format des données
  - Création/mise à jour du profil utilisateur
  - Création/associa des ressources migrées
  - Indexation et synchronisation
- **Notification** : Webhook optionnel ou polling pour informer de l'état

---

## 5. Post-conditions

- ✓ L'utilisateur et ses ressources ont été correctement migrés dans Bobbee
- ✓ Le fichier d'export a été sécurisé (stocké avec accès temporaire)
- ✓ Les credentials utilisés (tokens) ont expiré après traitement
- ✓ Tous les logs de migration sont disponibles pour audit
- ✓ Les identifiants de migration sont traçables via `resourceId`

---

## 6. Points Techniques Clés

### 6.1 Sécurité

| Aspect | Mécanisme |
|--------|-----------|
| **Authentification** | JWT tokens signés par les IDPs respectifs |
| **Transport** | HTTPS pour tous les échanges |
| **Accès au Storage** | URLs pré-signées temporaires (expire_in limitation) |
| **Isolation des données** | Chaque ressource a un resourceId unique et isolé |
| **Traçabilité** | Audit logs de tous les appels API |

### 6.2 Flux Asynchrone

- **Reconnaissance** : API Bobbee reçoit immédiatement un accusé de réception
- **Traitement** : Bobbee traite les données en arrière-plan
- **Notification** : Possibilité de webhooks ou polling pour le statut final
- **Résilience** : Retry automatique en cas d'indisponibilité temporaire

### 6.3 Gestion des Erreurs

| Étape | Erreur Possible | Récupération |
|-------|-----------------|-------------|
| Signup | Utilisateur déjà existant | Retour d'erreur approprié |
| Upload | Fichier corrompu | Retry upload après validation |
| Auth Bobbee | Credentials invalides | Vérifier configuration Bobbee |
| Import | Données invalides | Webhook d'erreur vers COGI |

---

## 7. Considérations de Sécurité

### 7.1 Authentification Multi-niveaux
- ✓ COGI s'authentifie auprès du Hub Data
- ✓ Hub Data s'authentifie auprès de ses IDPs
- ✓ Bobbee s'authentifie auprès de ses propres IDPs
- ✓ Bobbee s'authentifie auprès du Hub Data

### 7.2 Isolation des Données
- ✓ Chaque `resourceId` est unique et opaque pour COGI
- ✓ Pas d'accès direct à d'autres ressources d'utilisateurs
- ✓ Permissions granulaires basées sur les tokens

### 7.3 Expiration des Accès
- ✓ Tokens JWT : Durée limitée (ex: 1h)
- ✓ URLs pré-signées : Expiration courte (ex: 15 min)
- ✓ Révocation possible en cas de compromission

### 7.4 Audit et Conformité
- ✓ Logs de tous les téléchargements
- ✓ Logs de tous les appels API sensibles
- ✓ Traçabilité complète de `resourceId` → utilisateur → Bobbee

---

## 8. Variantes et Extensions

### 8.1 Migration par Lot
- Possibilité d'étendre pour migrer plusieurs utilisateurs en une seule opération
- Implémentation d'un endpoint batch dans API Bobbee

### 8.2 Synchronisation Continue
- Au lieu d'une migration one-shot, synchronisation périodique des mises à jour
- Implémentation de webhooks bidirectionnels

### 8.3 Rollback/Annulation
- Mécanisme d'annulation de migration en cas d'erreur
- Suppression de la ressource chez Bobbee si demandée

---

## 9. Diagramme de Séquence

Voir : [cogi_migration_flow.mmd](cogi_migration_flow.mmd)

Le diagramme détaille toutes les étapes du flux avec les échanges entre systèmes.
