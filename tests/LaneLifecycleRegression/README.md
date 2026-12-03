# Lane lifecycle and sampling regressions

Run with the installed Managed directory and freshly built RPF assembly:

```powershell
dotnet run --project tests/LaneLifecycleRegression/LaneLifecycleRegression.csproj -c Release -- '<Managed>' '<RealisticPathFinding.dll>'
```

The harness links the production lane-cost and observation policies against actual installed Game/Unity structs and mathematics. It exercises mode isolation, native restriction/cost preservation, hierarchy/highway classification, repeated native regeneration, disabled settings, density stepping, and conservative sampling across lane transitions/gaps/frame resets.

Metadata/IL checks inspect the actual freshly compiled adapter and installed native enqueue/scheduler contracts: exact managed boundaries, writer lifetime propagation, explicit public EntityQuery read-fence publication, missing-state bootstrap, and disabled BicycleOwner inclusion. No Unity world, native job, Harmony installation, memory/performance profiler or actual road/save operation executes. These checks supplement, rather than replace, the existing 74 regressions and official builds.
