using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using NUnit.Framework;
using PolyhydraGames.Core.Models.Streaming;

namespace PolyhydraGames.Core.Models.Tests;

public class RoomIdentityTests
{
    [Test]
    public void RoomId_SerializesAsPlainJsonString_AndRoundTrips()
    {
        var id = new RoomId { Value = "room-1" };
        var json = JsonSerializer.Serialize(id);

        Assert.That(json, Is.EqualTo("\"room-1\""));
        Assert.That(JsonSerializer.Deserialize<RoomId>(json), Is.EqualTo(id));
    }

    [Test]
    public void ActorId_SerializesAsPlainJsonString_AndRoundTrips()
    {
        var id = new ActorId { Value = "actor-7" };
        var json = JsonSerializer.Serialize(id);

        Assert.That(json, Is.EqualTo("\"actor-7\""));
        Assert.That(JsonSerializer.Deserialize<ActorId>(json), Is.EqualTo(id));
    }

    [Test]
    public void FromEvent_BuildsIdentityFromLegacyEvent()
    {
        var record = new RoomEventRecord { RoomId = "room-1", ActorId = "actor-7" };

        var identity = RoomIdentity.FromEvent(record);

        Assert.That(identity.RoomId.Value, Is.EqualTo("room-1"));
        Assert.That(identity.ActorId.Value, Is.EqualTo("actor-7"));
    }

    [Test]
    public void FromEvent_NullRoomId_Throws()
    {
        var record = new RoomEventRecord { RoomId = null!, ActorId = "actor-7" };

        Assert.That(() => RoomIdentity.FromEvent(record), Throws.InstanceOf<ArgumentNullException>());
    }

    [Test]
    public void FromEvent_EmptyOrWhitespaceRoomId_Throws()
    {
        Assert.That(() => RoomIdentity.FromEvent(new RoomEventRecord { RoomId = "", ActorId = "actor-7" }), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => RoomIdentity.FromEvent(new RoomEventRecord { RoomId = "   ", ActorId = "actor-7" }), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void FromEvent_NullOrWhitespaceActorId_Throws()
    {
        Assert.That(() => RoomIdentity.FromEvent(new RoomEventRecord { RoomId = "room-1", ActorId = null! }), Throws.InstanceOf<ArgumentNullException>());
        Assert.That(() => RoomIdentity.FromEvent(new RoomEventRecord { RoomId = "room-1", ActorId = "\t" }), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void FromEvent_NullRecord_Throws()
    {
        Assert.That(() => RoomIdentity.FromEvent(null!), Throws.InstanceOf<ArgumentNullException>());
    }

    [Test]
    public void ApplyTo_ReturnsCopyWithIdsSet_AndPreservesUnrelatedFields()
    {
        var timestamp = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var original = new RoomEventRecord
        {
            RoomId = "old-room",
            ActorId = "old-actor",
            Kind = RoomActivityKind.ChatMessage,
            DisplayName = "Viewer One",
            ActorRole = RoomActorRole.Viewer,
            IsGuest = true,
            TargetActorId = "target-9",
            Message = "hello",
            Details = "details",
            ConnectionId = "conn-3",
            SourceId = "src-4",
            OutputId = "out-5",
            Timestamp = timestamp,
        };
        var identity = new RoomIdentity(new RoomId { Value = "room-1" }, new ActorId { Value = "actor-7" });

        var copy = identity.ApplyTo(original);

        Assert.That(copy, Is.Not.SameAs(original));
        Assert.That(copy.RoomId, Is.EqualTo("room-1"));
        Assert.That(copy.ActorId, Is.EqualTo("actor-7"));
        Assert.That(copy.Kind, Is.EqualTo(RoomActivityKind.ChatMessage));
        Assert.That(copy.DisplayName, Is.EqualTo("Viewer One"));
        Assert.That(copy.ActorRole, Is.EqualTo(RoomActorRole.Viewer));
        Assert.That(copy.IsGuest, Is.True);
        Assert.That(copy.TargetActorId, Is.EqualTo("target-9"));
        Assert.That(copy.Message, Is.EqualTo("hello"));
        Assert.That(copy.Details, Is.EqualTo("details"));
        Assert.That(copy.ConnectionId, Is.EqualTo("conn-3"));
        Assert.That(copy.SourceId, Is.EqualTo("src-4"));
        Assert.That(copy.OutputId, Is.EqualTo("out-5"));
        Assert.That(copy.Timestamp, Is.EqualTo(timestamp));

        Assert.That(original.RoomId, Is.EqualTo("old-room"));
        Assert.That(original.ActorId, Is.EqualTo("old-actor"));
    }

    [Test]
    public void ApplyTo_WithDefaultWrapper_Throws()
    {
        var identity = new RoomIdentity(default, new ActorId { Value = "actor-7" });

        Assert.That(() => identity.ApplyTo(new RoomEventRecord()), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void ApplyTo_NullRecord_Throws()
    {
        var identity = new RoomIdentity(new RoomId { Value = "room-1" }, new ActorId { Value = "actor-7" });

        Assert.That(() => identity.ApplyTo(null!), Throws.InstanceOf<ArgumentNullException>());
    }

    [Test]
    public void Equality_IsByValue()
    {
        Assert.That(new RoomId { Value = "room-1" }, Is.EqualTo(new RoomId { Value = "room-1" }));
        Assert.That(new RoomId { Value = "room-1" }, Is.Not.EqualTo(new RoomId { Value = "room-2" }));
        Assert.That(new ActorId { Value = "actor-7" }, Is.EqualTo(new ActorId { Value = "actor-7" }));

        var a = new RoomIdentity(new RoomId { Value = "room-1" }, new ActorId { Value = "actor-7" });
        var b = new RoomIdentity(new RoomId { Value = "room-1" }, new ActorId { Value = "actor-7" });
        var c = new RoomIdentity(new RoomId { Value = "room-1" }, new ActorId { Value = "actor-8" });

        Assert.That(a, Is.EqualTo(b));
        Assert.That(a, Is.Not.EqualTo(c));
    }

    [Test]
    public void RoomId_AndActorId_AreDistinctTypes_WithNoCrossConversion()
    {
        Assert.That(typeof(ActorId), Is.Not.EqualTo(typeof(RoomId)));

        var conversions = typeof(RoomId).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Concat(typeof(ActorId).GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.Name is "op_Implicit" or "op_Explicit")
            .Where(m => IsCrossIdConversion(m.GetParameters()[0].ParameterType, m.ReturnType))
            .ToList();

        Assert.That(conversions, Is.Empty);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void RoomId_InvalidValue_Throws(string? value)
    {
        Assert.That(() => new RoomId { Value = value! }, Throws.InstanceOf<ArgumentException>());
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void ActorId_InvalidValue_Throws(string? value)
    {
        Assert.That(() => new ActorId { Value = value! }, Throws.InstanceOf<ArgumentException>());
    }

    [TestCase("\"\"")]
    [TestCase("\"  \"")]
    public void Deserialize_BlankJsonString_Throws(string json)
    {
        Assert.That(() => JsonSerializer.Deserialize<RoomId>(json), Throws.InstanceOf<Exception>().And.Matches<Exception>(e => e is ArgumentException || e is JsonException));
        Assert.That(() => JsonSerializer.Deserialize<ActorId>(json), Throws.InstanceOf<Exception>().And.Matches<Exception>(e => e is ArgumentException || e is JsonException));
    }

    [Test]
    public void ToString_AndImplicitStringConversion_ReturnValue()
    {
        var room = new RoomId { Value = "room-1" };
        var actor = new ActorId { Value = "actor-7" };
        string roomString = room;
        string actorString = actor;

        Assert.That(room.ToString(), Is.EqualTo("room-1"));
        Assert.That(actor.ToString(), Is.EqualTo("actor-7"));
        Assert.That(roomString, Is.EqualTo("room-1"));
        Assert.That(actorString, Is.EqualTo("actor-7"));
    }

    [Test]
    public void DefaultWrapper_ToString_IsEmpty()
    {
        Assert.That(default(RoomId).ToString(), Is.EqualTo(string.Empty));
        Assert.That(default(ActorId).ToString(), Is.EqualTo(string.Empty));
    }

    private static bool IsCrossIdConversion(Type from, Type to) =>
        (from == typeof(RoomId) && to == typeof(ActorId)) ||
        (from == typeof(ActorId) && to == typeof(RoomId));
}
