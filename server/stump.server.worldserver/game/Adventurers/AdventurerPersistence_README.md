# Système de Persistance des Adventurers

## Vue d'ensemble

Ce système permet aux adventurers (BotCharacter) de rester persistants lors des déconnexions et des défaites au combat, au lieu d'être automatiquement dismiss.

## Fonctionnalités

### 1. Persistance lors de la déconnexion
- Lorsqu'un joueur se déconnecte, ses adventurers sont sauvegardés avec toutes leurs caractéristiques
- Les adventurers sont conservés pendant **30 minutes** après la déconnexion
- Si le joueur se reconnecte dans ce délai, ses adventurers sont automatiquement restaurés

### 2. Survie lors des défaites au combat
- Les adventurers ne sont plus dismiss automatiquement lorsque le joueur perd un combat
- Ils sont respawnés à côté du propriétaire après la fin du combat
- Cela s'applique à tous les types de combats (PvM, PvP, etc.)

### 3. Restauration automatique
- À la reconnexion, le système vérifie si le joueur a des adventurers persistants
- Si oui, ils sont automatiquement restaurés avec leurs caractéristiques originales
- Un message informe le joueur que ses adventurers ont été restaurés

## Fichiers modifiés/créés

### Nouveaux fichiers :
- `AdventurerPersistenceManager.cs` : Gère la sauvegarde et restauration des adventurers
- `RestoreAdventurersCommand.cs` : Commande `/adventurer restore` pour restauration manuelle
- `AdventurerStatusCommand.cs` : Commande `/adventurer status` pour vérifier le statut

### Fichiers modifiés :
- `AdventurerManager.cs` : Intégration de la persistance
- `Character.cs` : Modification de la déconnexion et reconnexion
- `Fight.cs` : Modification de la gestion des défaites

## Commandes disponibles

### `/adventurer restore`
Permet de restaurer manuellement les adventurers persistants.
```
/adventurer restore
```

### `/adventurer status`
Affiche le statut des adventurers actifs et persistants.
```
/adventurer status
```

## Durée de persistance

Les adventurers sont conservés pendant **30 minutes** après la déconnexion. Passé ce délai, ils sont automatiquement supprimés du système de persistance.

## Nettoyage automatique

Une tâche de fond s'exécute toutes les 5 minutes pour nettoyer les adventurers expirés et maintenir la performance du système.

## Comportement attendu

1. **Combat perdu** : Les adventurers respawnent près du joueur
2. **Déconnexion** : Les adventurers sont sauvegardés pour 30 minutes
3. **Reconnexion (< 30 min)** : Les adventurers sont automatiquement restaurés
4. **Reconnexion (> 30 min)** : Les adventurers sont perdus, le joueur doit en invoquer de nouveaux

## Logging

Le système inclut un logging détaillé pour le débogage :
- Persistance des adventurers
- Restauration des adventurers
- Erreurs éventuelles
- Statistiques du système

## Notes techniques

- Les adventurers sont sauvegardés avec toutes leurs caractéristiques : niveau, expérience, race, nom, etc.
- Le système utilise des locks pour garantir la thread-safety
- La restauration se fait de manière asynchrone pour ne pas bloquer la connexion
- Le système est compatible avec les adventurers manuels et automatiques