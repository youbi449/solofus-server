# L'overlay serveur

## Le problème

Un client Dofus 2.x lit ses données statiques (objets, sorts, quêtes, PNJ,
monstres…) dans des fichiers **`.d2o`**, et ses textes dans un fichier
**`.d2i`**. Pour ajouter une quête, un PNJ ou une ligne de dialogue, la voie
classique est de :

1. extraire et modifier ces fichiers (repack D2O / D2I) ;
2. redistribuer le client modifié à chaque joueur, à chaque changement.

C'est lourd, fragile (ids qui se télescopent, fichiers qui divergent entre
joueurs) et ça bloque toute édition « à chaud ».

## La solution Solofus

Le serveur est la source de vérité. Le contenu custom vit en **base MySQL** et
le serveur l'envoie au client **quand il en a besoin**. Le client patché
(`client/DofusInvoker.swf`) le fusionne dans ses tables en mémoire, au-dessus
de ce que contiennent les `.d2o` / `.d2i` d'origine. Les fichiers d'origine
restent intacts.

```
 MySQL (stump_world)          WorldServer                       Client (DofusInvoker.swf patché)
 quests, npcs_templates,  ->  ClientOverlayService   ----->    intercepte le RawDataMessage,
 npc_profiles, langs …        (JSON, découpé en chunks)         fusionne dans GameData / I18N
                              RawDataMessage + préfixe
```

### Transport

Aucun message de protocole nouveau : l'overlay voyage dans un
`RawDataMessage` standard du protocole 2.73. Le contenu (octets UTF-8) commence
par un préfixe qui indique le type :

| Préfixe | Contenu | Format |
| --- | --- | --- |
| `SOLOFUS_GDATA:` | objets de jeu (équivalent d'enregistrements `.d2o`) | `{"module":"Quests","items":[{"id":123,"obj":{…}}]}` |
| `SOLOFUS_I18N:` | textes (équivalent d'entrées `.d2i`) | `{"pairs":[{"id":456,"text":"…"}]}` |

Un objet reçu **remplace l'objet complet** portant le même `id` dans le module
cible. Les envois volumineux sont découpés en plusieurs messages
(`SplitIntoChunks` / `SplitI18nPairsIntoChunks`) pour ne pas dépasser la taille
maximale d'un message.

### Modules envoyés

`Quests`, `QuestSteps`, `QuestObjectives`, `QuestObjectiveTypes`,
`QuestStepRewards`, `Achievements`, `AchievementCategories`,
`AchievementObjectives`, `AchievementRewards`, `Items`, `Npcs`, `NpcMessages`,
`NpcDialog`, `Monsters`.

### Quand c'est envoyé

À la volée, pas dans un gros paquet au login : choix du personnage (succès),
interaction avec un PNJ (`NpcDialog`, `Npcs`, `NpcMessages`), changement d'état
d'une quête (`Quests*`), etc. Les points d'appel sont les `Handlers/` du serveur
monde qui utilisent `ClientOverlayService.Instance`.

## Où regarder dans le code

| Fichier | Rôle |
| --- | --- |
| `server/stump.server.worldserver/Services/ClientOverlayService.cs` | Construit les modules JSON (quêtes, PNJ, objets, succès, textes), découpe en chunks |
| `server/stump.server.worldserver/Services/ClientOverlays/ClientOverlayPublisher.cs` | Ajoute le préfixe `SOLOFUS_GDATA:` / `SOLOFUS_I18N:` |
| `server/stump.server.worldserver/Services/ClientOverlays/RawDataClientOverlayTransport.cs` | Envoie le `RawDataMessage` |
| `server/stump.server.worldserver/game/Npcs/Profiles/` | Profils de PNJ et scènes de dialogue publiés en overlay |

Tables MySQL liées (dans `stump_world`) : `quests`, `quests_steps`,
`quests_objectives`, `quests_rewards`, `npcs_templates`, `npc_profiles`,
`dialog_scenes`, `dialog_replies`, `npcs_messages`, `langs` (textes),
`overlay_publication_log`.

## Ajouter du contenu

1. Insère ou modifie les lignes dans la base (quête, PNJ, textes dans `langs`).
2. Redémarre le WorldServer (ou republie le contenu s'il passe par un profil
   PNJ).
3. Reconnecte-toi : le client reçoit l'overlay, aucun fichier client à toucher.

## Ce qui reste côté client

- Le `DofusInvoker.swf` fourni dans `client/` doit remplacer celui de ton
  client 2.73.3.14 : sans lui, le préfixe `SOLOFUS_*` n'est pas reconnu et
  l'overlay est ignoré.
- Les ressources graphiques (maps, sprites, sons) restent celles du client
  d'origine. L'overlay couvre les **données et les textes**, pas les assets.
- Le serveur n'a **pas besoin** des `.d2o` / `.d2i` / `.dlm` du client : les
  données de jeu sont déjà dans le dump SQL.
