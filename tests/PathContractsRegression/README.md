# Path and clock contracts

Run `dotnet run --project tests/PathContractsRegression/PathContractsRegression.csproj -c Release` from the repository root.

The 15 checks use the actual installed game metadata and path structures, production patch declarations/cost adjustment and production RT clock interop. A settings double supplies the one penalty value; a clock fixture exercises late initialization, changed clock values, invalid data and disabled integration. No Unity world or Harmony installation is executed. Resolving the managed target does not establish that Burst-compiled call sites run its postfix.
