# Système de Slots Progressifs pour Adventurers

## Overview

Ce système implémente une progression basée sur le niveau pour les slots de adventurers, ainsi qu'un coût d'embauche progressif en kamas. L'objectif est d'empêcher le spam de 7 adventurers dès le début tout en gardant la feature fluide, intuitive et motivante.

## Fonctionnalités

### 1. Slots de adventurers basés sur le niveau

Le nombre maximum de adventurers qu'un joueur peut avoir dépend de son niveau :

| Niveau du joueur | Slots max |
|------------------|-----------|
| 1–4              | 1         |
| 5–9              | 2         |
| 10–39            | 3         |
| 40–64            | 4         |
| 65–89            | 5         |
| 90–119           | 6         |
| 120+             | 7         |

### 2. Coût d'embauche progressif

Jusqu'au niveau 20 inclus, l'embauche est gratuite sur tous les slots débloqués. Après le niveau 20, chaque nouveau adventurer a un coût croissant basé sur :
- Coût de base réduit : 500 kamas × niveau du adventurer
- Multiplicateur selon le slot :
  - Slot 1: x1.0
  - Slot 2: x1.25
  - Slot 3: x1.5
  - Slot 4: x1.75
  - Slot 5: x2.0
  - Slot 6: x2.25
  - Slot 7: x2.5

### 3. Messages informatifs

Le système fournit des messages clairs pour :
- Indiquer le nombre de slots disponibles
- Afficher le coût d'embauche
- Préciser les exigences pour le prochain slot
- Confirmer le paiement lors de l'embauche

## Implémentation technique

### Classes principales

#### AdventurerSlotManager
Gère les limitations basées sur le niveau du joueur.

Méthodes principales :
- `GetMaxAdventurersForLevel(int level)` : Retourne le nombre max de adventurers selon le niveau
- `CanAddAdventurer(Character character)` : Vérifie si le joueur peut ajouter un adventurer
- `GetNextSlotNumber(Character character)` : Retourne le numéro du prochain slot disponible
- `GetSlotStatusMessage(Character character)` : Génère un message sur le statut des slots

#### AdventurerCostCalculator
Calcule les coûts d'embauche progressifs.

Méthodes principales :
- `CalculateHiringCost(int adventurerLevel, int slotNumber)` : Calcule le coût d'embauche
- `CanAffordAdventurer(Character character, int adventurerLevel, int slotNumber)` : Vérifie si le joueur a les kamas nécessaires
- `TryPayForAdventurer(Character character, int adventurerLevel, int slotNumber)` : Tente de payer le adventurer

### Modifications apportées

#### AdventurerManager
- Remplacement de la constante `MaxAdventurersPerOwner` par `AdventurerSlotManager.GetMaxAdventurersForLevel(owner.Level)`
- Ajout de la vérification des kamas avant l'invocation
- Intégration des messages informatifs

#### AdventurerReply.cs
- Intégration du coût en kamas pour le recrutement via NPC
- Messages de succès incluant le coût payé
- Information sur les slots restants après l'embauche

#### SummonAdventurerCommand.cs
- Ajout de la vérification des slots et des kamas
- Nouvelle commande `/adventurer slots` pour afficher les informations sur les slots
- Messages améliorés avec coût et statut des slots

## Commandes joueur

### `/adventurer summon [race]`
Invoque un adventurer en respectant les limitations de slots et les coûts en kamas.

### `/adventurer dismiss`
Renvoie tous les adventurers du joueur.

### `/adventurer status`
Affiche le statut des adventurers actuels.

### `/adventurer slots`
Affiche des informations détaillées sur les slots de adventurers :
- Slots disponibles et utilisés
- Exigences pour le prochain slot
- Coûts d'embauche pour chaque slot

### `/adventurer manual [on|off|toggle]`
Active/désactive le mode manuel pour les adventurers.

## Exemples d'utilisation

### Joueur niveau 10
- Peut avoir 3 adventurers maximum
- Coût 1er adventurer niveau 10 : 0 kamas (gratuit jusqu'au niveau 20)
- Coût 2ème adventurer niveau 10 : 0 kamas (gratuit jusqu'au niveau 20)
- Coût 3ème adventurer niveau 10 : 0 kamas (gratuit jusqu'au niveau 20)

### Joueur niveau 50
- Peut avoir 5 adventurers maximum
- Coût 1er adventurer niveau 50 : 25,000 kamas (500 × 50 × 1.0)
- Coût 2ème adventurer niveau 50 : 31,250 kamas (500 × 50 × 1.25)

### Joueur niveau 100
- Peut avoir 6 adventurers maximum
- Coût 6ème adventurer niveau 100 : 112,500 kamas (500 × 100 × 2.25)

### Joueur niveau 120
- Peut avoir 7 adventurers maximum
- Coût 7ème adventurer niveau 120 : 150,000 kamas (500 × 120 × 2.5)

## Comportement en cas de dépassement

Les adventurers existants sont conservés si le joueur dépasse sa nouvelle limite (par exemple, un joueur niveau 15 avec 2 adventurers qui passe niveau 20). Cependant, il ne pourra pas en ajouter de nouveaux jusqu'à être au bon niveau.

## Évolution future

Ce système est conçu pour être facilement configurable :
- Les paliers de niveaux peuvent être ajustés dans `AdventurerSlotManager.GetMaxAdventurersForLevel`
- Le coût de base et les multiplicateurs peuvent être modifiés dans `AdventurerCostCalculator`
- De nouvelles monnaies ou mécaniques de paiement peuvent être ajoutées

## Tests recommandés

1. Tester l'invocation à différents niveaux (1, 5, 10, 20, 50, 80, 100, 200)
2. Vérifier les coûts pour chaque slot
3. Tester le comportement quand le joueur n'a pas assez de kamas
4. Tester la commande `/adventurer slots` à différents niveaux
5. Vérifier que les adventurers existants sont conservés lors du passage de niveau
