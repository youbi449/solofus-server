# Guide d'installation

Testé sous Windows 11 avec MySQL 8.4, Visual Studio Build Tools 2022 et le
.NET SDK 8. Les serveurs sont des applications .NET Framework 4.6.1.

## 1. Prérequis

| Outil | Pourquoi |
| --- | --- |
| **MySQL 8.0+** (testé 8.4) | Bases `stump_auth` et `stump_world`. Le dump utilise des collations MySQL 8 : MySQL 5.7 ne convient pas. |
| **Visual Studio Build Tools 2022** (ou Visual Studio) avec « .NET Framework 4.6.1 targeting pack » | Restauration NuGet `packages.config` et compilation |
| **.NET SDK** (testé 8.0) | Commande `dotnet build` |
| Un **client Dofus 2.73.3.14** | Non fourni : à toi de l'obtenir |

## 2. Récupérer les sources et les paquets

```powershell
git clone <url-du-depot> solofus
cd solofus
& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe" `
  server\stump.server.worldserver\Stump.Server.WorldServer.sln -t:restore -p:RestorePackagesConfig=true
```

Les paquets arrivent dans `packages/` (`NuGet.config` fixe ce dossier). Les
avertissements `NU1902` sur `SharpCompress` sont connus.

## 3. Installer la base de données

```powershell
.\SQL\install.ps1 -Password "<mot de passe root MySQL>"
```

Options : `-MysqlHost`, `-Port` (3306 par défaut), `-User`, `-MysqlBin`.
Sans `-Password`, le script lit `MYSQL_PWD` ou te le demande. Durée : 1 à
3 minutes. **Les bases `stump_auth` et `stump_world` existantes sont écrasées.**

Sous Linux/macOS, équivalent :

```bash
mysql -uroot -p < SQL/install/01_stump_auth.sql
gunzip -c SQL/install/02_stump_world.sql.gz | mysql -uroot -p
```

Contenu et limites du dump : [SQL/README.md](../SQL/README.md).

## 4. Compiler

```powershell
dotnet build gui\Stump.GUI.AuthConsole\Stump.GUI.AuthConsole.csproj -c Debug
dotnet build gui\Stump.GUI.WorldConsole\Stump.GUI.WorldConsole.csproj -c Debug
```

Sortie : `Run\Debug\AuthServer\` et `Run\Debug\WorldServer\`.

## 5. Configurer

Copie les modèles de `config/` dans les dossiers de sortie :

| Source | Destination |
| --- | --- |
| `config/auth_config.xml` | `Run\Debug\AuthServer\` |
| `config/commands.xml` | `Run\Debug\AuthServer\` et `Run\Debug\WorldServer\` |
| `config/world_config.xml` | `Run\Debug\WorldServer\` |
| `config/world_populate.xml` | `Run\Debug\WorldServer\` |

Puis, dans chaque `*_config.xml` copié, renseigne le mot de passe MySQL
(`<Password />` des blocs `DatabaseConfiguration`) et, si besoin, le port
(`3306` par défaut). Points à connaître :

- `auth_config.xml` : `Port` 443 est l'écoute du serveur d'authentification ;
  `IpcPort` 9100 relie Auth et World.
- `world_config.xml` : `Host` (127.0.0.1) et `Port` 3467 sont l'adresse
  annoncée aux clients. Pour jouer à distance, mets ton IP publique ou ton
  nom DNS.
- Ces fichiers contiennent un mot de passe : `Run/` est ignoré par git, ne les
  commite jamais.

## 6. Lancer les serveurs

**L'AuthServer d'abord, le WorldServer ensuite.**

```powershell
.\Start_AUTH.bat
.\Start_WORLD.bat
```

(`Start_All.bat` fait les deux. Chaque script recompile ; `--no-build` saute
la compilation.) Le démarrage est correct quand on voit, côté World,
`IPC connection etablished` puis `Access to auth. server granted`, et que les
ports 443 (Auth), 9100 (IPC) et 3467 (World) écoutent.

## 7. Brancher le client

1. Prends ton client Dofus **2.73.3.14**.
2. Remplace son `DofusInvoker.swf` (dossier `app/`) par
   [`client/DofusInvoker.swf`](../client/DofusInvoker.swf). Fais une copie de
   l'original avant. C'est ce fichier qui reçoit l'[overlay](overlay.md).
3. Dans le `config.xml` du client, pointe `connection.host` vers ton
   AuthServer, au format `Nom:adresse:port` :

   ```xml
   <entry key="connection.host">Solofus:127.0.0.1:443</entry>
   ```

4. Lance le client avec les identifiants de test passés en arguments (sans
   eux, le client réclame le lanceur Ankama) :

   ```powershell
   .\Dofus.exe --username=test --ticket=test
   ```

   Les identifiants sont vérifiés par **ton** AuthServer, pas par Ankama.

> Cette partie reproduit la configuration de développement de l'auteur. Le
> client est un logiciel Ankama que ce dépôt ne distribue pas.

## 8. Premiers pas

- Compte : `test` / `test`, rôle Administrator. Crée un personnage au premier
  lancement.
- Console du WorldServer : tape `help` pour lister les commandes.
- Ajoute d'autres comptes en insérant une ligne dans `stump_auth.accounts`
  (`PasswordHash` : le compte `test` utilise un MD5 ; `Role` de 1 à 5).

## Dépannage

| Symptôme | Cause probable |
| --- | --- |
| `Impossible de charger le fichier ou l'assembly 'K4os…'` | Restauration NuGet oubliée : refaire l'étape 2 puis recompiler |
| Auth démarre puis `NullReferenceException` dans `OnShutdown` | L'initialisation a échoué plus haut : lis la première erreur du log |
| `Access denied` MySQL | Mot de passe ou port faux dans `*_config.xml` |
| World ne se connecte pas à l'Auth | Démarre l'Auth d'abord ; `IpcAddress` (Auth) = adresse d'Auth vue par le World |
| Le client affiche « connexion uniquement via l'application Ankama Launcher » | Arguments `--username` / `--ticket` manquants |
