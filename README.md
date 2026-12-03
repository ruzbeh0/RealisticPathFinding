# Realistic PathFinding

Realistic PathFinding makes citizen route choice feel closer to real life by making path selection aware of more realistic factors such as wait times, transfer burden, congestion, and personal preferences.

## What this mod changes

- Makes transit, walking, and driving choices react to more realistic costs and comfort.
- Adds configurable weighting for travel-time estimates and route penalties.
- Lets you tune settings between realism and traffic/efficiency behavior.

## Transit behavior

- Adds transit waiting time into route decisions.
- Favors timetabled modes (rail/ship/air) with a lower perceived wait.
- Applies transfer penalties so trips with multiple transfers are less attractive than direct routes.
- Reduces attraction of crowded stops.
- Lets you configure comfort weights separately for:
  - Bus
  - Tram
  - Subway
  - Train

## Walking behavior

- Uses age-based walking speeds across the population (roughly around 3 mph on average).
- Applies long-distance aversion so very long pure-walk trips are chosen less often.

## Driving behavior

- Adds turn delay penalties at intersections, with extra cost for sharp turns and U-turns.
- Prefers road hierarchy so main roads are favored over neighborhood cut-throughs and alleys.
- Applies congestion avoidance so heavily trafficked roads are avoided.

## Controls

- All features are exposed through in-game sliders for easy tuning.
- Useful for balancing realism vs system performance or throughput, depending on your city scale.

## Compatibility

- Not compatible with **Lazy Pedestrians**.

## Mod metadata

- **Mod ID:** 121226
- **Current version:** 0.9.8
- **Supported game version:** 1.7.*
- **Forum:** [Realistic PathFinding](https://forum.paradoxplaza.com/forum/threads/realistic-pathfinding-mod.1861163/)
- **GitHub:** [github.com/ruzbeh0/RealisticPathFinding](https://github.com/ruzbeh0/RealisticPathFinding)
- **Discord:** [Channel link](https://discord.com/channels/1024242828114673724/1422653000597372989)
