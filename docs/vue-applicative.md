Vue architecture applicative

Dernière modification : 15/04/2026

Date de la dernière revue globale : 15/04/2026

Statut du document : DRAFT
Introduction

La vue applicative décrit le périmètre fonctionnel de Hub Data, les modules applicatifs qui le composent et les flux majeurs avec les systèmes clients et consommateurs.
Documentation de référence

N°
	

Version
	

Titre/URL du document
	

Détail

1
	

2026-04
	

Approche Data IsaCompta - bobbee.ppt
	

 

 
	

 
	

 
	

 

 
	

 
	

 
	

 
Non statué
Points nécessitant une étude complémentaire

Sujet
	

Détail
	

Statut
	

Porteur du sujet
	

Échéance

Access grant direct sur le stockage objet
	

L’accès au service sans contrôle applicatif ni isolation de données
	

DONE
	

jfavre
	

2026-05

Indicateurs d’usage fonctionnel 
	

req/s,
Volume de transfert moyen,
nbTenant| nbCompteService

	

WIP
	

jfavre
	

2026-05
Hypothèses

ID
	

Détail

HA1 
	

Le premier cas d'usage cible est un échange système à système entre COGI, Hub Data et Bobbee sans IHM métier dédiée. 

HA2 
	

Les consommateurs techniques disposeront d'un identifiant porté par l'IdP et d'un claim tenant_id stable. (code ISAGR ou équivalent) 

HA3 
	

Les fichiers stockés sont temporaires et ne constituent pas un système d'archivage. 
Contexte général
Objectifs

Hub Data a pour objectif de fournir un point central, simple et sécurisé pour déposer un fichier, l'associer à un tenant, le rendre téléchargeable via une URL temporaire contrôlée. L'architecture cible doit limiter le couplage entre producteurs et consommateurs en évitant les échanges directs de binaires entre applications partenaires.
Existant

COGI génère un ensemble de fichier d'import et Bobbee le consomme. Hub Data s'insère comme composant d'échange sécurisé entre ces applications.
Positionnement dans le SI

L'application se positionne comme un service transverse de transfert de ressources, exposé par API REST. Elle ne porte pas la logique métier de migration elle-même ; elle fournit un service technique mutualisable de dépôt, de distribution contrôlée et de traçabilité minimale.
Acteurs
Acteurs internes

Acteur
	

Description
	

Population
	

Localisation

Hub Data API 
	

Module central exposant les endpoints de stockage, génération d'access grant, téléchargement et suppression 
	

1 module logique 
	

Cloud

IdP 
	

Fournisseur d'identité interne pour les clients techniques Hub Data 
	

1 composant partagé 
	

Cloud

Système de supervision 
	

Collecte les métriques et états de santé de l'API 
	

N/A 
	

Cloud
Acteurs externes

Acteur
	

Description
	

Population
	

Localisation

COGI / outil de migration 
	

Produit les fichiers d'import et appelle l'API pour stocker la ressource puis générer l'URL sécurisée 
	

Faible, comptes techniques 
	

On-Premise

Bobbee 
	

Consommateur du lien de téléchargement sécurisé pour récupérer le fichier d'import 
	

Faible, comptes techniques 
	

Cloud
Nature et sensibilité des données et traitements

Processus métier
	

Finalité
	

Catégories de données manipulées
	

Classification
	

D
	

I
	

C
	

T

Dépôt de fichier d'intégration 
	

Transférer un fichier d'un producteur technique vers Hub Data 
	

Fichier métier, nom humain, métadonnées simples, identifiant tenant 
	

Diffusion restreinte 
	

Moyen 
	

Élevé 
	

Élevé 
	

Moyen 

Distribution contrôlée 
	

Permettre à un consommateur autorisé de télécharger un fichier via une URL temporaire 
	

Jeton d'accès, identifiant ressource, données techniques de téléchargement 
	

Diffusion restreinte 
	

Élevé 
	

Élevé 
	

Élevé 
	

Élevé 

Administration des accès techniques 
	

Identifier les comptes de service et leurs permissions 
	

Claims JWT, rôles, scopes, identifiants clients 
	

Interne 
	

Moyen 
	

Élevé 
	

Élevé 
	

Moyen 

Légende
	

Classification

(D)isponibilité, (I)ntégrité, (C)onfidentialité, (T)trace ou preuve 
	

Public, Interne, Diffusion restreinte, Confidentiel 
Contraintes
Contraintes budgétaires

Le sujet ne contient pas d'enveloppe budgétaire formalisée. L'architecture retenue privilégie donc des composants standards et largement diffusés pour le développement et l’exploitation: base de données documentaire, stockage objet, IdP, gestionnaire de secrets, stack de supervision, compute performant.
Contraintes planning

Le projet vise une première mise à disposition rapide pour un flux de migration. Cette contrainte favorise une API simple, un faible nombre de modules et un environnement de référence exécutable en local indépendant de services fournit pas des cloud providers
Urbanisation

Les règles applicatives cibles sont les suivantes :

    les applications clientes appellent Hub Data uniquement via HTTP(S) et JWT ;

    aucun client ne doit accéder directement à la base de données documentaire ou au stockage objet (à valider);

    les téléchargements ne reposent pas sur un partage réseau mais sur une URL éphémère ;

    l'identité et les droits sont délégués au fournisseur d'identité ;

    Hub Data ne porte pas de logique métier de transformation du contenu, uniquement un service de dépôt et restitution.

Contraintes juridiques

Les fichiers et métadonnées peuvent contenir des données métier sensibles, voire des données personnelles selon le flux d'import. À ce titre, les principes RGPD de minimisation, limitation de durée de conservation et traçabilité doivent s'appliquer. Les durées de rétention finales restent à confirmer avec le métier.
Exigences
Exigences stratégiques

    le service doit être réutilisable par plusieurs flux d'intégration sans modification du cœur applicatif ; 

    l'intégration d'un nouveau client technique doit passer prioritairement par la configuration d'identité et non par un développement spécifique ;

    le service doit rester simple à exploiter par une petite équipe, une implémentation client d’API web.

Exigences d'interopérabilité

    les échanges applicatifs se font via API REST sur HTTP(S) ;

    les données de contrôle sont transportées en JSON et les binaires en multipart/form-data ou en flux HTTP ;

    l'authentification doit reposer sur des jetons JWT;

    le service doit pouvoir être consommé par des clients grâce à un contrat HTTP explicite.

Exigences sur la gestion de la concurrence

    plusieurs tenants doivent pouvoir stocker et télécharger en parallèle sans collision d'identifiants ni d'objets ;

    un access grant ne doit être consommé qu'une seule fois du point de vue métier ;

    la suppression d'une ressource doit révoquer les access grants encore ouverts.

Exigences sur les modes dégradés

    si le gestionnaire de secrets est indisponible et désactivé, l'application doit pouvoir utiliser un secret d'environnement pour signer les access grants ;

    l'indisponibilité de la stack de supervision ne doit pas empêcher le service de traiter les requêtes métier ;

    l'indisponibilité de la base de données documentaire, du stockage objet ou de l'IdP place l'API en non prêt (healthcheck).

Exigences d'archivage

N/A. Le service ne constitue pas une GED d'archivage ni un SAE.
Exigences sur les durées de rétention

Nature de la donnée
	

Durée maximale de rétention

Fichiers déposés dans Hub Data 
	

à définir/confirmer par flux 

Access grants et traces associées 
	

à définir/confirmer par flux 

Journaux techniques et métriques détaillées 
	

90 jours maximum côté exploitation 

Configuration d'identité et secrets 
	

Selon la politique SSI du projet
Architecture cible
Architecture applicative générale

L'application cible est une API REST stateless exposée par un serveur http. La logique métier de dépôt, génération d'accès et restitution est centralisée dans le domaine applicatif. La persistance des métadonnées et autorisations temporaires est portée par une base de données documentaire, tandis que les binaires compressés sont stockés dans un stockage objet. L'authentification technique repose sur un IdP. Les métriques et états de santé sont exposés pour la supervision.

Dans le flux principal :

    COGI s'authentifie auprès de l'IdP et obtient un JWT technique ;

    COGI créé une session d’upload avec les metadata;

    HubData fournit un identifiant de ressource et une url d’upload sécurisé

    COGI upload la ressource via l’url sécurisé

    COGI transmet l’identifiant de la ressource au service consommateur ;

    Bobbee s'authentifie auprès de l'IdP et obtient un JWT technique ;

    Bobbee créé un demande d’accès à la ressource 

    Bobbee télécharge la ressource

Architecture applicative détaillée
Principes ayant dicté les choix

    un seul module API pour limiter la complexité initiale ;

    séparation claire entre API, métier et infrastructure ;

    stockage binaire et stockage de métadonnées dissociés ;

    identité externalisée ;

    observabilité native dès la première version.

Inventaire des modules

Module
	

Responsabilité
	

Zone

HubData.Api 
	

Expose les endpoints REST, applique l'authentification JWT, les politiques d'autorisation et la résolution du tenant 
	

Zone applicative 

HubData.Application 
	

Orchestre les cas d'usage de stockage, génération d'access grant, téléchargement et suppression 
	

Zone applicative 

HubData.Infrastructure 
	

Implémente la base de données documentaire, le stockage objet, l'IdP, le gestionnaire de secrets, la compression et l'observabilité 
	

Zone technique 

HubData.Client 
	

Fournit un client HTTP typé pour intégrations .NET 
	

Zone cliente 
Liens entre modules

ID
	

Source
	

Destination
	

Mode
	

Description

1 
	

COGI 
	

HubData.Api 
	

LE 
	

Stockage de ressource via POST /api/v1/resources 

2 
	

COGI 
	

HubData.Api 
	

LE 
	

Création d'access grant via POST /api/v1/resources/{resourceId}/access-grants 

3 
	

COGI 
	

Bobbee 
	

A 
	

Transmission de la commande d'import et de l'URL sécurisée 

4 
	

Bobbee 
	

HubData.Api 
	

L 
	

Téléchargement du fichier via URL sécurisée 

5 
	

HubData.Api 
	

Base de données documentaire 
	

LE 
	

Lecture et écriture des métadonnées et access grants 

6 
	

HubData.Api 
	

Stockage objet 
	

LE 
	

Écriture et lecture des binaires compressés 

7 
	

HubData.Api 
	

IdP 
	

A 
	

Validation des JWT et bootstrap d'un compte technique 

Modes: (L)ecture, (E)criture, (A)uth

 
Trajectoires de migrations

La trajectoire cible est incrémentale :

    étape 1 : prise en charge du flux COGI vers Bobbee ;

    étape 2 : mutualisation à d'autres flux de transfert interne ;

    étape 3 : ajout de quotas, purge automatisée et mécanismes d'audit renforcés.

    étape 4 : mise en place d’architecture évènementiel et de contrôle de souscription aux évènement et connecteurs webhook

Le retour arrière principal consiste à désactiver l'usage de Hub Data pour un flux donné et à revenir à son mécanisme d'échange précédent, sous réserve que ce mécanisme soit encore maintenu côté appelants.
Archivage

N/A.
Purges

La cible applicative prévoit :

    une purge planifiée des ressources au terme de leur rétention ;

    la purge des access grants expirés ou consommés ;

    la purge des journaux techniques selon la politique d'exploitation.

L'implémentation de ces traitements reste à réaliser dans le code applicatif ou dans l'outillage d'exploitation.
Matrice des flux applicatifs

Source
	

Destination
	

Type de réseau
	

Protocole
	

Mode

COGI 
	

HubData.Api 
	

LAN/VPN 
	

HTTPS + JWT 
	

LE 

HubData.Api 
	

IdP 
	

LAN 
	

HTTPS 
	

A 

HubData.Api 
	

Base de données documentaire 
	

LAN 
	

TCP base documentaire 
	

LE 

HubData.Api 
	

Stockage objet 
	

LAN 
	

S3/HTTP(S) 
	

LE 

Bobbee 
	

HubData.Api 
	

LAN/VPN 
	

HTTPS 
	

L 

Modes: (L)ecture, (E)criture, (A)ccès