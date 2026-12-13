using System;
using Yoyoyopo5.ValueWrapper;

namespace PolyhydraGames.Core.Models.Streaming;

/// <summary>Typed identifier for a streaming room. Serializes as a plain JSON string.</summary>
[Wrapper<string>]
public readonly partial record struct RoomId
{
    /// <summary>The underlying identifier. Must not be null, empty, or whitespace.</summary>
    /// <exception cref="ArgumentException">The value is null, empty, or whitespace.</exception>
    public required string Value
    {
        get;
        init => field = string.IsNullOrWhiteSpace(value)
            ? throw new ArgumentException("RoomId must not be null, empty, or whitespace.", nameof(value))
            : value;
    }

    /// <summary>Returns the underlying identifier, or an empty string for a default instance.</summary>
    public override string ToString() => Value ?? string.Empty;

    /// <summary>Converts the identifier to its underlying string.</summary>
    /// <param name="id">The identifier to convert.</param>
    public static implicit operator string(RoomId id) => id.Value;
}

/// <summary>Typed identifier for an actor in a streaming room. Serializes as a plain JSON string.</summary>
[Wrapper<string>]
public readonly partial record struct ActorId
{
    /// <summary>The underlying identifier. Must not be null, empty, or whitespace.</summary>
    /// <exception cref="ArgumentException">The value is null, empty, or whitespace.</exception>
    public required string Value
    {
        get;
        init => field = string.IsNullOrWhiteSpace(value)
            ? throw new ArgumentException("ActorId must not be null, empty, or whitespace.", nameof(value))
            : value;
    }

    /// <summary>Returns the underlying identifier, or an empty string for a default instance.</summary>
    public override string ToString() => Value ?? string.Empty;

    /// <summary>Converts the identifier to its underlying string.</summary>
    /// <param name="id">The identifier to convert.</param>
    public static implicit operator string(ActorId id) => id.Value;
}

/// <summary>
/// Typed room and actor identity. The legacy wire DTO <see cref="RoomEventRecord"/> keeps plain strings;
/// convert explicitly with <see cref="FromEvent"/> and <see cref="ApplyTo"/>.
/// </summary>
public sealed record RoomIdentity(RoomId RoomId, ActorId ActorId)
{
    /// <summary>Builds a validated identity from a legacy event. Throws if either ID is null, empty, or whitespace.</summary>
    public static RoomIdentity FromEvent(RoomEventRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.RoomId, nameof(record.RoomId));
        ArgumentException.ThrowIfNullOrWhiteSpace(record.ActorId, nameof(record.ActorId));

        return new RoomIdentity(
            new RoomId { Value = record.RoomId },
            new ActorId { Value = record.ActorId });
    }

    /// <summary>Returns a copy of <paramref name="record"/> with RoomId and ActorId set from this identity. All other fields are preserved.</summary>
    public RoomEventRecord ApplyTo(RoomEventRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(RoomId.Value, nameof(RoomId));
        ArgumentException.ThrowIfNullOrWhiteSpace(ActorId.Value, nameof(ActorId));

        return record with
        {
            RoomId = RoomId.Value,
            ActorId = ActorId.Value,
        };
    }
}
