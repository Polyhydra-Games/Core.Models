# Changelog

All notable changes to `PolyhydraGames.Core.Models` are recorded here.

## Unreleased — BREAKING

Package version line: `4.0.0.<run_number>` (`VersionPrefix` 4.0.0, previously 3.0.0). This is a major release.

### Breaking: target frameworks

- `PolyhydraGames.Core.Models` targets `net11.0` only. `net10.0` and `net8.0` are no longer targeted (previously `net10.0;net8.0`).
- Minimum consumer framework: **.NET 11** (`net11.0`). Consumers still on net8.0 or net10.0 cannot restore this package (NU1202) and must move to .NET 11 before upgrading.

### Breaking: dependencies

- `PolyhydraGames.Core.Interfaces` moves from 3.0.0.26 to 4.0.0.45 and reaches consumers transitively. Consumer-side renames for that package (`INavigator` to `INavigatorAsync`, `IInitialize` to `IInitializeAsync`, `IInitializeDataSource<T>` to `IInitializeDataSourceAsync<T>`) are listed in `docs/migrations/core-v4.json`.
- Adds `Yoyoyopo5.ValueWrapper` 1.1.2 as a package dependency (transitive for consumers).

### Public API

- No public type or member present in 3.0.0 was removed or re-signed. This was checked by comparing public declaration lines under `Models/` between `origin/main` and `origin/dev`; every difference is an addition.
- Added: `OperationOutcome<T>` union (`OperationSucceeded<T>`, `OperationInvalid`, `OperationFailed`) with `OperationOutcomeMapper.FromDto` and `ToDto`.
- Added: `AssetSource` union (`LocalAssetSource`, `ProviderAssetSource`, `RemoteAssetSource`) and `AssetSources`.
- Added: `RoomId` and `ActorId` record structs wrapping `string` (implicit conversion to `string`), and `RoomIdentity` with `FromEvent` and `ApplyTo`.

### Not consumer-facing

- The CI publish job derives its SDK from `global.json`, so the SDK pin lives in one place.
- `LangVersion` 15.0 and nullable warnings as errors apply to this repository's build only.

See `docs/release-notes/2026-12-13-mig-1449-net11-baseline.md` for the net11 baseline record.
