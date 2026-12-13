# Solofus

**Un Dofus 2.73 qui vit côté serveur : des compagnons IA, des contrats, un
monde peuplé, et du contenu qui change sans repatcher le client.**

Solofus est un serveur privé Dofus (client Flash/AIR **2.73.3.14**) écrit en
C# / .NET Framework 4.6.1 sur la base de l'émulateur Stump
(BehaviorIsManaged). Là où un serveur privé classique rejoue le jeu tel
quel, Solofus ajoute ses propres systèmes de progression et pousse son
contenu au client à la volée.

> English summary: a private Dofus 2.73 server (C#, .NET Framework 4.6.1,
> MySQL 8) derived from Stump. Its twist: AI companions ("Adventurers"), a
> bounty/contract progression system, a populated world, an NPC-driven market,
> and a server-side **overlay** that delivers custom quests, NPC dialogs and
> texts to the client at runtime instead of repacking `.d2o` / `.d2i` files.

## Le principe

1. **Progresser sans dépendre d'un groupe.** Les *Adventurers* sont des
   compagnons IA que l'on recrute et qui combattent à nos côtés. Les *primes*
   donnent des objectifs et une progression pilotée par le serveur.
2. **Un monde qui n'est pas vide.** Des personnages IA peuplent les zones, un
   marché tenu par le serveur ne s'assèche pas.
3. **Le serveur est la source de vérité, y compris pour le contenu.** Quêtes,
   dialogues de PNJ et textes sont en base de données et envoyés au client par
   un **overlay**. Éditer le jeu, c'est éditer des lignes SQL : aucun
   repack des `.d2o` / `.d2i`, aucun client à redistribuer.

## Les nouveautés

### Compagnons IA : les Adventurers

- Personnages recrutables auprès d'un PNJ, qui **combattent avec toi** en
  PvM et PvP, avec un moteur tactique commun à toutes les classes (placement de
  départ intelligent en PvE, déplacements, choix des sorts).
- Les classes sont couvertes de Féca à Forgelance, y compris les plus récentes
  (Steamer, Éliotrope et son réseau de portails, Huppermage, Ouginak).
- **Slots progressifs** : 1 compagnon au niveau 1, jusqu'à 7 au niveau 120.
  Recrutement gratuit jusqu'au niveau 20, puis coût croissant en kamas selon le
  niveau du compagnon et le slot.
- **Persistance** : un compagnon survit à une défaite et reste 30 minutes après
  ta déconnexion.
- Chaque combat peut écrire une trace de décision (une ligne par tour : sort,
  cible, PA/PM, raisons du choix) pour comprendre ou corriger un comportement.

### Primes (bounties)

- **Tableaux de contrats** dans les villes, dont des tableaux de milice
  Bonta / Brâkmar à partir du niveau 50.
- **Campagne de progression** par paliers, avec choix de voie et cycles de
  contrats, suivie dans un **carnet natif du client** (livre de quêtes).
- **Embuscades de chasseurs**, sur option : on décide d'être chassable.
- **Trésors** de prime, **réputation par zone**, succès de contrats, lien avec
  le bestiaire.
- Le **coffre du havre-sac grandit** avec la progression des primes.

### Un monde peuplé

- **Population** de personnages IA décoratifs répartis par sous-zone (densité
  par carte éligible) : ils flânent, voyagent, récoltent. Un PNJ est évincé
  quand la sous-zone de destination est pleine.
- Les cartes de récolte sont **épinglées** sur la carte du monde et la
  mini-carte ; recherche de ressources insensible à la casse.
- **Zones de placement de combat rotatives** : les zones bleue/rouge d'une
  carte ne sont plus figées.

### Économie et artisanat

- **Marché serveur** : un HDV alimenté par le système (stock, prix de base,
  limites d'achat/vente journalières par compte), à côté des ventes des
  joueurs.
- **Familiers** : drops rares sur la famille de monstres du lore, starters en
  boutique, une part de familiers prodiges.
- **Liste de courses** de recettes avec parcours HDV, disponibilité en banque
  dans les écrans de recettes.
- **Forgemagie pour débutants** : risque par ligne, lexique, historique
  cliquable, compteurs de runes.

### Social

- Guildes : **rangs**, **coffre de guilde**, **journal**, **candidatures** et
  recrutement.
- **Alliances** : rangs, prismes, fiche et annuaire.
- **Maisons et enclos** achetables et revendables à la porte.
- Percepteurs avec sorts ordonnés, cadeaux de compte, builds de personnage,
  signalement de joueurs, recherche d'équipe pour donjons.

### Migration 2.51 → 2.73

Le serveur a été migré du client 2.51 vers le **2.73.3.14** : protocole
renuméroté, handshake d'authentification refait, constantes et limites
relevées (suivis de quêtes, presets, effets…). Les messages et types du
protocole 2.73 sont dans `DofusProtocol/`.

## L'overlay : au lieu de repacker les D2O/D2I

Les données statiques de Dofus (objets, quêtes, PNJ, textes) vivent dans des
fichiers `.d2o` / `.d2i` côté client. Ajouter une quête ou un dialogue, c'est
d'ordinaire les repacker puis redistribuer le client à tous les joueurs.

Solofus stocke le contenu custom en **base MySQL** et le **pousse au client à
la volée** (choix du personnage, dialogue PNJ, quêtes, succès…) dans un
`RawDataMessage` : préfixe `SOLOFUS_GDATA:` pour les objets de jeu,
`SOLOFUS_I18N:` pour les textes. Le `DofusInvoker.swf` patché fusionne ces
données en mémoire, au-dessus des fichiers d'origine, qui restent intacts.
Détails, modules et format : **[Docs/overlay.md](Docs/overlay.md)**.

## Installer (Windows)

Prérequis : MySQL 8.0+, Visual Studio Build Tools 2022 avec le targeting pack
.NET Framework 4.6.1, .NET SDK, un client Dofus 2.73.3.14 que **tu fournis**.

```powershell
# 1. Restaurer les paquets NuGet (packages.config -> dossier packages/)
& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe" `
  server\stump.server.worldserver\Stump.Server.WorldServer.sln -t:restore -p:RestorePackagesConfig=true

# 2. Installer les bases (écrase stump_auth / stump_world)
.\SQL\install.ps1 -Password "<mot de passe root MySQL>"

# 3. Compiler les deux serveurs (sortie dans Run\Debug\)
dotnet build gui\Stump.GUI.AuthConsole\Stump.GUI.AuthConsole.csproj -c Debug
dotnet build gui\Stump.GUI.WorldConsole\Stump.GUI.WorldConsole.csproj -c Debug

# (optionnel) tests unitaires du serveur monde
dotnet test server\Stump.Server.WorldServer.Tests\Stump.Server.WorldServer.Tests.csproj
```

Ensuite : copier les modèles de `config/` dans `Run\Debug\AuthServer` et
`Run\Debug\WorldServer`, renseigner le mot de passe MySQL, lancer
`Start_AUTH.bat` puis `Start_WORLD.bat` (ou `Start_All.bat`), brancher le
client. Pas-à-pas complet : **[Docs/installation.md](Docs/installation.md)**.

Compte de test fourni par le dump : `test` / `test` (administrateur).
**Change-le** avant d'exposer le serveur.

## Contenu du dépôt

| Dossier | Rôle |
| --- | --- |
| `server/Stump.Server.AuthServer` | Authentification (comptes, liste des mondes, tickets) |
| `server/stump.server.worldserver` | Serveur de jeu : combats, IA, primes, quêtes, PNJ, guildes, alliances, HDV, overlay… |
| `server/Stump.Server.BaseServer` | Réseau, commandes, config, plugins partagés |
| `server/Stump.Server.WorldServer.Tests` | Tests unitaires du serveur monde |
| `core/` | `Stump.Core` (utilitaires, I/O, tâches) et `Stump.ORM` (accès MySQL) |
| `DofusProtocol/` | Messages, types et enums du protocole 2.73, classes D2O |
| `gui/` | Consoles `Stump.GUI.AuthConsole` / `Stump.GUI.WorldConsole` |
| `SQL/install/` | Dump d'installation (voir [SQL/README.md](SQL/README.md)) |
| `config/` | Modèles de configuration sans secret |
| `client/DofusInvoker.swf` | `DofusInvoker.swf` 2.73 patché pour Solofus (reçoit l'overlay) |

## Avertissements

- **Dofus** est une marque d'Ankama Games. Ce projet n'est ni affilié à
  Ankama, ni approuvé par Ankama.
- Le dépôt ne fournit pas le client du jeu. Il contient un
  `DofusInvoker.swf` modifié et une base de données dérivée des données du jeu
  officiel (items, sorts, cartes, textes). Tu es responsable de l'usage que tu
  en fais. Retrait sur demande d'un ayant droit.
- Aucune donnée joueur n'est incluse : le dump ne contient ni comptes réels,
  ni personnages, ni e-mails, ni adresses IP.

## Licence

[GNU GPL v3](LICENSE) ou ultérieure. Le code hérité de Stump est publié sous
GPL v2 ou ultérieure (voir les en-têtes des fichiers de `core/`).
