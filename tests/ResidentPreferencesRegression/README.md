# Resident route preferences

Run `dotnet run --project tests/ResidentPreferencesRegression/ResidentPreferencesRegression.csproj -c Release` from the repository root.

The harness links the production resident walking/bicycle preference helper and the installed Unity mathematics assembly. Its 15 checks cover neutral settings, distance boundaries, smooth/monotonic walking aversion, disabled ramps, and bounded very short/long bicycle penalties. It does not execute ECS, navigation, ride seating, boarding, visitor queues, Harmony, or the game.
