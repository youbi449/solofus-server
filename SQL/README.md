# Base de données

Deux bases MySQL 8 : `stump_auth` (comptes, mondes) et `stump_world`
(contenu du jeu + données joueurs).

## Installer

```powershell
.\SQL\install.ps1 -Password "<mot de passe root MySQL>"
```

Ou à la main : `SQL/install/01_stump_auth.sql`, puis
`SQL/install/02_stump_world.sql.gz` (décompressé ~230 Mo). Les dumps font
`DROP TABLE` : toute base du même nom est **écrasée**. Voir aussi
[Docs/installation.md](../Docs/installation.md).

## Ce que contient le dump

**Avec données** (contenu de jeu, `stump_world`) : objets, sorts, effets,
monstres, drops, cartes et cellules, déclencheurs, PNJ, dialogues, quêtes,
succès, recettes, métiers, donjons, textes (`langs`, `langs_ui`), profils et
scènes de l'overlay, etc. (132 tables).

**Structure seule, vides** (données joueurs, 69 tables côté world + 6 côté
auth) : `accounts`, `characters*`, `guilds*`, `guild_*`, `alliance*`,
`bidhouse_items`, `mounts`, `houses` (sans propriétaire), historique du marché
(`server_market_transactions`…), états de primes (`bounty_*` joueurs),
`overlay_publication_log`, etc. La liste exacte est dans l'en-tête de chaque
table du dump : une table sans `INSERT` est vide.

**Seed auth** : `groups`, `worlds` (monde « Solofus », 127.0.0.1:3467) et un
compte de test.

| Login | Mot de passe | Rôle |
| --- | --- | --- |
| `test` | `test` | 5 (Administrator) |

Change ou supprime ce compte avant d'exposer ton serveur.

## Ce qui n'y est volontairement pas

- Aucun compte, personnage, e-mail, adresse IP, ticket ou hash de mot de passe
  réels.
- Aucune table de sauvegarde interne (`_bak_*`, `*_backup`).
- Les annonces (`announces`) : vides, à renseigner.

## Notes techniques

- Jeu de caractères `utf8mb4` ; les colonnes binaires (sorts, effets) sont en
  `--hex-blob`.
- `solofus_local_migrations` liste les migrations déjà appliquées au moment du
  dump.
- Mise à jour : ajoute tes scripts SQL dans `SQL/migrations/` (dossier
  versionné, vide au départ).
