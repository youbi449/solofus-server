# Solofus

Serveur privé **Dofus 2.73** écrit en C# (.NET Framework 4.6.1), basé sur
l'émulateur Stump de BehaviorIsManaged.
Il cible le client Flash/AIR **2.73.3.14**.

> English summary: a private Dofus 2.73 server (C#, .NET Framework 4.6.1,
> MySQL 8) derived from Stump. Custom quests, NPC dialogs and texts are pushed
> to the client at runtime through a server **overlay** instead of repacking
> `.d2o` / `.d2i` files. See [Docs/overlay.md](Docs/overlay.md) and
> [Docs/installation.md](Docs/installation.md).

## Ce que contient le dépôt

| Dossier | Rôle |
| --- | --- |
| `server/Stump.Server.AuthServer` | Serveur d'authentification (comptes, liste des mondes, tickets) |
| `server/stump.server.worldserver` | Serveur de jeu : combats, IA, quêtes, PNJ, guildes, alliances, HDV, overlay client… |
| `server/Stump.Server.BaseServer` | Réseau, commandes, config, plugins partagés Auth/World |
| `server/Stump.Server.WorldServer.Tests` | Tests unitaires du serveur monde |
| `core/` | `Stump.Core` (utilitaires, I/O, tâches) et `Stump.ORM` (accès MySQL) |
| `DofusProtocol/` | Messages, types et enums du protocole 2.73, classes D2O |
| `gui/` | Consoles `Stump.GUI.AuthConsole` / `Stump.GUI.WorldConsole` (exécutables) |
| `SQL/install/` | Dump d'installation prêt à l'emploi (voir [SQL/README.md](SQL/README.md)) |
| `config/` | Modèles de configuration sans secret |
| `client/DofusInvoker.swf` | `DofusInvoker.swf` 2.73 patché pour Solofus (reçoit l'overlay) |

## Démarrage rapide (Windows)

Prérequis : MySQL 8.0+, Visual Studio Build Tools 2022 (ou VS) avec le
targeting pack .NET Framework 4.6.1, .NET SDK, un client Dofus 2.73.3.14 que
**tu fournis**.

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
client. Le pas-à-pas complet est dans **[Docs/installation.md](Docs/installation.md)**.

Compte de test fourni par le dump : `test` / `test` (administrateur).
**Change-le** avant d'exposer le serveur.

## L'overlay serveur (au lieu de repacker les D2O/D2I)

Les données statiques de Dofus (objets, quêtes, PNJ, textes) vivent dans des
fichiers `.d2o` / `.d2i` côté client. Pour ajouter une quête ou un dialogue, la
méthode classique est de les repacker et de redistribuer le client à tout le
monde.

Solofus fait autrement : le contenu custom est stocké en base MySQL, et le
serveur le **pousse au client à la volée** (choix du personnage, dialogue PNJ, quêtes, succès…) dans un message `RawDataMessage`
(`SOLOFUS_GDATA:` pour les objets de jeu, `SOLOFUS_I18N:` pour les textes). Le
`DofusInvoker.swf` patché fusionne ces données en mémoire. Résultat : on édite
la base, pas le client, et les joueurs n'ont rien à retélécharger.
Détails, modules et format : **[Docs/overlay.md](Docs/overlay.md)**.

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
