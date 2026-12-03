# Compiled trip migration contracts

Run after an official isolated RPF build:

```powershell
dotnet run --project tests/TripMigrationContracts --configuration Release -- "C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed" "C:\Users\User\Documents\Repos\.tmp\rpf-1.6.5-20261126\user-data-release\Mods\RealisticPathFinding\RealisticPathFinding.dll"
```

The 27 checks read actual installed Game metadata and the compiled RPF assembly's
managed IL. They cover cooldown expiry inputs, both purpose/maximum-cost paths,
prefab walking speeds, vehicle-class writes, activity query exclusion, visitor
departure writers/producers, failed-path penalty recovery, district/ride pet
rules and the retained RPF load guard. They also verify both buyer destination
searches supply their personal-car/delivery-truck class masks, inspect the
installed lane restriction intersection, and execute the pathfinder's pure
ordinary-road restriction branches for matching, omitted and unrelated vehicle
classes. These cases do not access native containers or ECS. They do not execute a Unity world,
Burst jobs, citizen travel or save/load, and therefore do not prove gameplay behavior.
