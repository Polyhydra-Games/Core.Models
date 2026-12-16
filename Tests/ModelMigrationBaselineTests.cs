using System.Reflection;
using System.Text.Json;
using NUnit.Framework;
using PolyhydraGames.Core.Models.Api;
using PolyhydraGames.Core.Models.Media;
using PolyhydraGames.Core.Models.Streaming;

namespace PolyhydraGames.Core.Models.Tests;

/// <summary>
/// MIG-1449 baseline: pins public names and JSON behavior (populated, missing, malformed) of the
/// types proposed for ownership review, so a later move can be proven behavior-neutral.
/// No public type moves in this slice.
/// </summary>
public class ModelMigrationBaselineTests
{
    private const string PopulatedResult =
        """{"Success":true,"Message":"ok","Value":{"AssetId":"a1","Kind":2},"Errors":[{"Field":"f","Code":"c","Message":"m"}],"Warnings":["w"],"Metadata":{"k":"v"}}""";

    private const string PopulatedAsset =
        """{"AssetId":"poster:1","Title":"T","Description":"D","Kind":4,"Role":"poster","Url":"https://cdn.example.com/p.jpg","SourceId":"tmdb:1","SourceName":"TMDb","Location":{"RootId":"cdn","RelativePath":"p.jpg"},"Metadata":{"k":"v"}}""";

    private const string PopulatedStreamSource =
        """{"SourceId":"src-1","Kind":1,"DisplayName":"OBS","Endpoint":"rtmp://x","BrowserEndpoint":null,"IsPrimary":true,"IsFallback":false,"Metadata":{"k":"v"}}""";

    [TestCase(typeof(ApiOperationResult), "PolyhydraGames.Core.Models.Api.ApiOperationResult")]
    [TestCase(typeof(ApiOperationResult<>), "PolyhydraGames.Core.Models.Api.ApiOperationResult`1")]
    [TestCase(typeof(MediaAssetReference), "PolyhydraGames.Core.Models.Media.MediaAssetReference")]
    [TestCase(typeof(MediaAssetReferenceKind), "PolyhydraGames.Core.Models.Media.MediaAssetReferenceKind")]
    [TestCase(typeof(StreamSource), "PolyhydraGames.Core.Models.Streaming.StreamSource")]
    [TestCase(typeof(StreamOutput), "PolyhydraGames.Core.Models.Streaming.StreamOutput")]
    [TestCase(typeof(StreamAdapterStatus), "PolyhydraGames.Core.Models.Streaming.StreamAdapterStatus")]
    [TestCase(typeof(StreamCommandResult), "PolyhydraGames.Core.Models.Streaming.StreamCommandResult")]
    [TestCase(typeof(RoomSnapshot), "PolyhydraGames.Core.Models.Streaming.RoomSnapshot")]
    public void PublicTypeNames_AreStable(Type type, string expectedFullName)
    {
        Assert.That(type.FullName, Is.EqualTo(expectedFullName));
        Assert.That(type.IsPublic, Is.True);
        Assert.That(type.Assembly.GetName().Name, Is.EqualTo("PolyhydraGames.Core.Models"));
    }

    private static readonly string[] ApiResultProps = new[] { "Errors", "Message", "Metadata", "Success", "Value", "Warnings" };
    private static readonly string[] AssetProps = new[] { "AssetId", "Description", "Kind", "LocalFile", "Location", "Metadata", "Role", "SourceId", "SourceName", "Title", "Url" };
    private static readonly string[] SourceProps = new[] { "BrowserEndpoint", "DisplayName", "Endpoint", "IsFallback", "IsPrimary", "Kind", "Metadata", "SourceId" };
    private static readonly string[] OutputProps = new[] { "DisplayName", "Endpoint", "IsMirror", "IsPrimary", "Kind", "Metadata", "OutputId", "Strict" };

    [Test]
    public void PublicPropertyNames_AreStable()
    {
        Assert.That(PublicProps(typeof(ApiOperationResult<>)), Is.EqualTo(ApiResultProps));
        Assert.That(PublicProps(typeof(MediaAssetReference)), Is.EqualTo(AssetProps));
        Assert.That(PublicProps(typeof(StreamSource)), Is.EqualTo(SourceProps));
        Assert.That(PublicProps(typeof(StreamOutput)), Is.EqualTo(OutputProps));
        Assert.That(PublicProps(typeof(RoomSnapshot)), Does.Contain("RoomId"));
        Assert.That(PublicProps(typeof(StreamAdapterStatus)), Does.Contain("AdapterId"));
    }

    [Test]
    public void MediaAssetReferenceKind_NumericValues_AreStable()
    {
        Assert.That((int)MediaAssetReferenceKind.LocalFile, Is.EqualTo(1));
        Assert.That((int)MediaAssetReferenceKind.CdnAsset, Is.EqualTo(2));
        Assert.That((int)MediaAssetReferenceKind.Poster, Is.EqualTo(4));
        Assert.That((int)MediaAssetReferenceKind.External, Is.EqualTo(99));
    }

    // ---- ApiOperationResult<T> ----

    [Test]
    public void ApiOperationResultOfT_Populated_Deserializes()
    {
        var r = JsonSerializer.Deserialize<ApiOperationResult<MediaAssetReference>>(PopulatedResult);

        Assert.That(r, Is.Not.Null);
        Assert.That(r!.Success, Is.True);
        Assert.That(r.Message, Is.EqualTo("ok"));
        Assert.That(r.Value!.AssetId, Is.EqualTo("a1"));
        Assert.That(r.Value.Kind, Is.EqualTo(MediaAssetReferenceKind.CdnAsset));
        Assert.That(r.Errors.Single().Code, Is.EqualTo("c"));
        Assert.That(r.Warnings.Single(), Is.EqualTo("w"));
        Assert.That(r.Metadata["k"], Is.EqualTo("v"));
    }

    [Test]
    public void ApiOperationResultOfT_Missing_UsesDefaults()
    {
        var r = JsonSerializer.Deserialize<ApiOperationResult<string>>("{}");

        Assert.That(r!.Success, Is.False);
        Assert.That(r.Message, Is.EqualTo(""));
        Assert.That(r.Value, Is.Null);
        Assert.That(r.Errors, Is.Empty);
        Assert.That(r.Warnings, Is.Empty);
        Assert.That(r.Metadata, Is.Empty);
    }

    [Test]
    public void ApiOperationResultOfT_ExplicitNullCollections_AreNullNotDefaulted()
    {
        // Baseline quirk: nullable-oblivious init setters accept JSON null.
        var r = JsonSerializer.Deserialize<ApiOperationResult<string>>(
            """{"Errors":null,"Warnings":null,"Metadata":null,"Message":null}""");

        Assert.That(r!.Errors, Is.Null);
        Assert.That(r.Warnings, Is.Null);
        Assert.That(r.Metadata, Is.Null);
        Assert.That(r.Message, Is.Null);
    }

    [Test]
    public void ApiOperationResultOfT_ExtraFieldsAreIgnored_CaseIsSensitiveByDefault()
    {
        var r = JsonSerializer.Deserialize<ApiOperationResult<string>>("""{"success":true,"Extra":1,"Value":"v"}""");

        Assert.That(r!.Success, Is.False);
        Assert.That(r.Value, Is.EqualTo("v"));
    }

    [TestCase("""{"Success":"yes"}""")]
    [TestCase("""{"Errors":"nope"}""")]
    [TestCase("""{"Value":{"unterminated":""")]
    [TestCase("not json")]
    [TestCase("")]
    public void ApiOperationResultOfT_Malformed_Throws(string json)
    {
        Assert.That(() => JsonSerializer.Deserialize<ApiOperationResult<string>>(json), Throws.InstanceOf<JsonException>());
    }

    [Test]
    public void ApiOperationResultOfT_JsonNullLiteral_ReturnsNull()
    {
        Assert.That(JsonSerializer.Deserialize<ApiOperationResult<string>>("null"), Is.Null);
    }

    [Test]
    public void ApiOperationResultOfT_Serialize_PropertyOrderIsStable()
    {
        var json = JsonSerializer.Serialize(new ApiOperationResult<string> { Success = true, Value = "v" });

        Assert.That(json, Is.EqualTo("""{"Success":true,"Message":"","Value":"v","Errors":[],"Warnings":[],"Metadata":{}}"""));
    }

    // ---- MediaAssetReference ----

    [Test]
    public void MediaAssetReference_Populated_Deserializes()
    {
        var a = JsonSerializer.Deserialize<MediaAssetReference>(PopulatedAsset)!;

        Assert.That(a.AssetId, Is.EqualTo("poster:1"));
        Assert.That(a.Kind, Is.EqualTo(MediaAssetReferenceKind.Poster));
        Assert.That(a.Location!.RootId, Is.EqualTo("cdn"));
        Assert.That(a.Metadata["k"], Is.EqualTo("v"));
    }

    [Test]
    public void MediaAssetReference_Missing_KindDefaultsToExternal()
    {
        var a = JsonSerializer.Deserialize<MediaAssetReference>("{}")!;

        Assert.That(a.Kind, Is.EqualTo(MediaAssetReferenceKind.External));
        Assert.That(a.AssetId, Is.Null);
        Assert.That(a.Url, Is.Null);
        Assert.That(a.Location, Is.Null);
        Assert.That(a.LocalFile, Is.Null);
        Assert.That(a.Metadata, Is.Empty);
    }

    [Test]
    public void MediaAssetReference_UnknownNumericKind_IsPreserved()
    {
        var a = JsonSerializer.Deserialize<MediaAssetReference>("""{"Kind":1234}""")!;

        Assert.That((int)a.Kind, Is.EqualTo(1234));
        Assert.That(Enum.IsDefined(a.Kind), Is.False);
    }

    [TestCase("""{"Kind":"Poster"}""")] // no string enum converter registered
    [TestCase("""{"Kind":true}""")]
    [TestCase("""{"Metadata":{"k":1}}""")]
    [TestCase("""{"Location":"flat"}""")]
    [TestCase("""{"AssetId":""")]
    public void MediaAssetReference_Malformed_Throws(string json)
    {
        Assert.That(() => JsonSerializer.Deserialize<MediaAssetReference>(json), Throws.InstanceOf<JsonException>());
    }

    [Test]
    public void MediaAssetReference_Populated_RoundTripsUnchanged()
    {
        var a = JsonSerializer.Deserialize<MediaAssetReference>(PopulatedAsset)!;
        var again = JsonSerializer.Deserialize<MediaAssetReference>(JsonSerializer.Serialize(a))!;

        Assert.That(again.AssetId, Is.EqualTo(a.AssetId));
        Assert.That(again.Kind, Is.EqualTo(a.Kind));
        Assert.That(again.Location!.RelativePath, Is.EqualTo(a.Location!.RelativePath));
        Assert.That(again.Metadata, Is.EqualTo(a.Metadata));
    }

    // ---- Streaming ids (plain string ids on records) ----

    [Test]
    public void StreamSource_Populated_Deserializes()
    {
        var s = JsonSerializer.Deserialize<StreamSource>(PopulatedStreamSource)!;

        Assert.That(s.SourceId, Is.EqualTo("src-1"));
        Assert.That(s.Kind, Is.EqualTo(StreamSourceKind.ObsRtmp));
        Assert.That(s.IsPrimary, Is.True);
        Assert.That(s.BrowserEndpoint, Is.Null);
        Assert.That(s.Metadata!["k"], Is.EqualTo("v"));
    }

    [Test]
    public void StreamSource_Missing_IdIsNullAndOptionalsDefault()
    {
        var s = JsonSerializer.Deserialize<StreamSource>("{}")!;

        Assert.That(s.SourceId, Is.Null);
        Assert.That(s.Kind, Is.EqualTo(StreamSourceKind.EzcapLive));
        Assert.That(s.IsPrimary, Is.False);
        Assert.That(s.Metadata, Is.Null);
    }

    [Test]
    public void StreamOutput_And_RoomSnapshot_Ids_MissingBehavior()
    {
        var o = JsonSerializer.Deserialize<StreamOutput>("{}")!;
        var room = JsonSerializer.Deserialize<RoomSnapshot>("{}")!;

        Assert.That(o.OutputId, Is.Null);
        Assert.That(room.RoomId, Is.EqualTo(string.Empty));
        Assert.That(room.ActiveSourceId, Is.Null);
        Assert.That(room.Participants, Is.Empty);
    }

    [Test]
    public void StreamOutput_And_RoomSnapshot_Ids_Populated()
    {
        var o = JsonSerializer.Deserialize<StreamOutput>("""{"OutputId":"out-1","Kind":2,"DisplayName":"Twitch"}""")!;
        var room = JsonSerializer.Deserialize<RoomSnapshot>("""{"RoomId":"room-1","ActiveSourceId":"src-1","ActiveOutputId":"out-1"}""")!;

        Assert.That(o.OutputId, Is.EqualTo("out-1"));
        Assert.That(o.Kind, Is.EqualTo(StreamOutputKind.TwitchRtmp));
        Assert.That(room.RoomId, Is.EqualTo("room-1"));
        Assert.That(room.ActiveSourceId, Is.EqualTo("src-1"));
        Assert.That(room.ActiveOutputId, Is.EqualTo("out-1"));
    }

    [TestCase("""{"SourceId":123}""")]
    [TestCase("""{"Kind":"ObsRtmp"}""")]
    [TestCase("""{"IsPrimary":"true"}""")]
    [TestCase("""{"SourceId":""")]
    public void StreamSource_Malformed_Throws(string json)
    {
        Assert.That(() => JsonSerializer.Deserialize<StreamSource>(json), Throws.InstanceOf<JsonException>());
    }

    [Test]
    public void RoomSnapshot_MalformedRoomId_Throws()
    {
        Assert.That(() => JsonSerializer.Deserialize<RoomSnapshot>("""{"RoomId":{"x":1}}"""), Throws.InstanceOf<JsonException>());
    }

    private static string[] PublicProps(Type t) =>
        t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(p => p.Name)
            .Where(n => n != "EqualityContract")
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
}
