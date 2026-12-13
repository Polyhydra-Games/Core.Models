# Core.Models 4 consumer migration

This breaking line requires .NET 11 and PolyhydraGames.Core.Interfaces 4.
Stage Interfaces first, then restore Models with the same approved package
source, build the consumer on .NET 11 and check its transitive package graph.
Use the versioned [migration registry](../migrations/core-v4.json) for exact
type routes. The version numbers describe local candidates until publication.

## Wire compatibility

Keep ApiOperationResult<T> on the wire. Use OperationOutcomeMapper.FromDto
for validated outcomes and ToDto to return to the existing envelope. A success
requires a payload and zero errors. A failure must leave the payload at its
default. A default non-nullable value cannot be distinguished from omission.
For legacy JSON, handle explicit nulls before converting the envelope.

RoomIdentity.FromEvent validates the room and actor strings. ApplyTo creates a
copy of the event. The generated RoomId and ActorId converters preserve string
JSON values. Avoid default structs and check incoming IDs for blank values.

Use AssetSources for posters or trailers with one or more local paths,
provider keys or absolute HTTP(S) URIs. Keep MediaAssetReference as the
transport contract. No existing public type is removed by these additions.

## Validation

Run `dotnet test -c Release` and `dotnet pack Models/PolyhydraGames.Core.Models.csproj -c Release`.
Restore a clean .NET 11 application with only Models and Global from the
candidate feed. Confirm Interfaces 4 resolves transitively, exercise the DTO
round trip and verify the compiler rejects assigning ActorId to RoomId.
A .NET 10 restore should report NU1202. Track the migration in MIG-1450,
MIG-1451 and MIG-1452.
