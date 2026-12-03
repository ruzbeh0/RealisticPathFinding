# Purchase-channel regression checks

Run from the repository root:

```powershell
dotnet run --project tests/ShoppingChannelRegression/ShoppingChannelRegression.csproj -c Release
```

The harness links the production policy used by `RPFResourceBuyerSystem` and the installed Unity.Mathematics assembly. It checks all physical/online/virtual/success combinations and native channel-choice boundaries with explicit economy settings. It does not assert prefab defaults or real-world shopping shares.

These checks do not execute sales settlement, seller search, ECS scheduling or a game save. Source comparison and the official build cover the rebased native implementation separately; single settlement, actual journeys, replenishment and RT integration still require a running city.
