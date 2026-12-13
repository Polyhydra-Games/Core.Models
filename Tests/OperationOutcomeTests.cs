using System.Collections.Generic;
using System.Text.Json;
using NUnit.Framework;
using PolyhydraGames.Core.Models.Api;

namespace PolyhydraGames.Core.Models.Tests;

public class OperationOutcomeTests
{
    private static readonly string[] FallbackWarning = ["Using fallback sorting."];
    private static readonly string[] TrimWarning = ["Trimmed whitespace."];
    private static readonly string[] BothWarnings = ["Using fallback sorting.", "Trimmed whitespace."];
    private static readonly string[] RetryWarning = ["Retry later."];
    private static readonly string[] FirstWarning = ["first"];

    private static string Describe<T>(OperationOutcome<T> outcome) => outcome switch
    {
        OperationSucceeded<T> => "succeeded",
        OperationInvalid => "invalid",
        OperationFailed => "failed"
    };

    private static OperationInvalid AsInvalid<T>(OperationOutcome<T> outcome)
    {
        if (outcome is OperationInvalid invalid)
        {
            return invalid;
        }

        Assert.Fail("Expected OperationInvalid.");
        return null!;
    }

    private static OperationFailed AsFailed<T>(OperationOutcome<T> outcome)
    {
        if (outcome is OperationFailed failed)
        {
            return failed;
        }

        Assert.Fail("Expected OperationFailed.");
        return null!;
    }

    private static ApiValidationIssue Issue(string? field, string? code, string message) => new()
    {
        Field = field,
        Code = code,
        Message = message,
        Metadata = new Dictionary<string, string> { ["source"] = "test" }
    };

    [Test]
    public void ExhaustiveSwitch_CoversAllThreeCases()
    {
        var succeeded = OperationOutcomeMapper.FromDto(new ApiOperationResult<string> { Success = true, Value = "ok" });
        var invalid = OperationOutcomeMapper.FromDto(new ApiOperationResult<string>
        {
            Success = false,
            Errors = [Issue("title", "required", "Title is required.")]
        });
        var failed = OperationOutcomeMapper.FromDto(new ApiOperationResult<string> { Success = false, Message = "boom" });

        Assert.That(Describe(succeeded), Is.EqualTo("succeeded"));
        Assert.That(Describe(invalid), Is.EqualTo("invalid"));
        Assert.That(Describe(failed), Is.EqualTo("failed"));
    }

    [Test]
    public void FromDto_SelectsCaseByEnvelopeShape()
    {
        var succeeded = OperationOutcomeMapper.FromDto(new ApiOperationResult<int> { Success = true, Value = 7 });
        var invalid = OperationOutcomeMapper.FromDto(new ApiOperationResult<int>
        {
            Success = false,
            Errors = [Issue("count", "range", "Too large.")]
        });
        var failed = OperationOutcomeMapper.FromDto(new ApiOperationResult<int> { Success = false });

        Assert.That(succeeded is OperationSucceeded<int>, Is.True);
        Assert.That(invalid is OperationInvalid, Is.True);
        Assert.That(failed is OperationFailed, Is.True);
    }

    [Test]
    public void JsonRoundTrip_ThroughFromDtoAndToDto_PreservesSuccessEnvelope()
    {
        var original = new ApiOperationResult<string>
        {
            Success = true,
            Message = "Saved",
            Value = "show-42",
            Warnings = ["Using fallback sorting."],
            Metadata = new Dictionary<string, string> { ["operation"] = "save-show" }
        };

        var json = JsonSerializer.Serialize(original);
        var deserialized = JsonSerializer.Deserialize<ApiOperationResult<string>>(json);
        var mapped = OperationOutcomeMapper.ToDto(OperationOutcomeMapper.FromDto(deserialized!));
        var roundTrip = JsonSerializer.Deserialize<ApiOperationResult<string>>(JsonSerializer.Serialize(mapped));

        Assert.That(roundTrip, Is.Not.Null);
        Assert.That(roundTrip!.Success, Is.True);
        Assert.That(roundTrip.Message, Is.EqualTo("Saved"));
        Assert.That(roundTrip.Value, Is.EqualTo("show-42"));
        Assert.That(roundTrip.Errors, Is.Empty);
        Assert.That(roundTrip.Warnings, Is.EqualTo(FallbackWarning));
        Assert.That(roundTrip.Metadata["operation"], Is.EqualTo("save-show"));
    }

    [Test]
    public void JsonRoundTrip_InvalidEnvelope_PreservesIssuesAndWarnings()
    {
        var original = new ApiOperationResult<string>
        {
            Success = false,
            Message = "Rejected",
            Errors = [Issue("title", "required", "Title is required.")],
            Warnings = ["Trimmed whitespace."],
            Metadata = new Dictionary<string, string> { ["operation"] = "save-show" }
        };

        var json = JsonSerializer.Serialize(original);
        var deserialized = JsonSerializer.Deserialize<ApiOperationResult<string>>(json);
        var mapped = OperationOutcomeMapper.ToDto(OperationOutcomeMapper.FromDto(deserialized!));
        var roundTrip = JsonSerializer.Deserialize<ApiOperationResult<string>>(JsonSerializer.Serialize(mapped));

        Assert.That(roundTrip, Is.Not.Null);
        Assert.That(roundTrip!.Success, Is.False);
        Assert.That(roundTrip.Message, Is.EqualTo("Rejected"));
        Assert.That(roundTrip.Value, Is.Null);
        Assert.That(roundTrip.Errors, Has.Count.EqualTo(1));
        Assert.That(roundTrip.Errors[0].Field, Is.EqualTo("title"));
        Assert.That(roundTrip.Errors[0].Code, Is.EqualTo("required"));
        Assert.That(roundTrip.Errors[0].Metadata["source"], Is.EqualTo("test"));
        Assert.That(roundTrip.Warnings, Is.EqualTo(TrimWarning));
        Assert.That(roundTrip.Metadata["operation"], Is.EqualTo("save-show"));
    }

    [Test]
    public void FromDto_SuccessWithErrors_IsRejected()
    {
        var dto = new ApiOperationResult<string>
        {
            Success = true,
            Value = "ok",
            Errors = [Issue(null, "warn", "Still flagged.")]
        };

        Assert.That(() => OperationOutcomeMapper.FromDto(dto), Throws.ArgumentException);
    }

    [Test]
    public void FromDto_SuccessWithNullPayload_IsRejected()
    {
        var dto = new ApiOperationResult<string> { Success = true, Value = null };

        Assert.That(() => OperationOutcomeMapper.FromDto(dto), Throws.ArgumentException);
    }

    [Test]
    public void FromDto_FailureWithPopulatedReferencePayload_IsRejected()
    {
        var dto = new ApiOperationResult<string> { Success = false, Value = "leftover" };

        Assert.That(() => OperationOutcomeMapper.FromDto(dto), Throws.ArgumentException);
    }

    [Test]
    public void FromDto_FailureWithPopulatedValueTypePayload_IsRejected()
    {
        var dto = new ApiOperationResult<int> { Success = false, Value = 5 };

        Assert.That(() => OperationOutcomeMapper.FromDto(dto), Throws.ArgumentException);
    }

    [Test]
    public void FromDto_FailureWithDefaultValueTypePayload_IsAccepted()
    {
        var dto = new ApiOperationResult<int> { Success = false, Message = "nope" };

        var outcome = OperationOutcomeMapper.FromDto(dto);

        Assert.That(outcome is OperationFailed, Is.True);
    }

    [Test]
    public void FromDto_NullEnvelope_IsRejected()
    {
        Assert.That(() => OperationOutcomeMapper.FromDto<string>(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void FromDto_NullMessageOrCollections_AreRejected()
    {
        Assert.That(() => OperationOutcomeMapper.FromDto(new ApiOperationResult<string> { Success = true, Value = "ok", Message = null! }), Throws.ArgumentNullException);
        Assert.That(() => OperationOutcomeMapper.FromDto(new ApiOperationResult<string> { Success = true, Value = "ok", Warnings = null! }), Throws.ArgumentNullException);
        Assert.That(() => OperationOutcomeMapper.FromDto(new ApiOperationResult<string> { Success = true, Value = "ok", Metadata = null! }), Throws.ArgumentNullException);
        Assert.That(() => OperationOutcomeMapper.FromDto(new ApiOperationResult<string> { Success = false, Errors = null! }), Throws.ArgumentNullException);
    }

    [Test]
    public void FromDto_NullEntriesInsideErrorsOrWarnings_AreRejected()
    {
        var nullIssue = new ApiOperationResult<string>
        {
            Success = false,
            Errors = [null!]
        };
        var nullWarning = new ApiOperationResult<string>
        {
            Success = true,
            Value = "ok",
            Warnings = [null!]
        };

        Assert.That(() => OperationOutcomeMapper.FromDto(nullIssue), Throws.ArgumentException);
        Assert.That(() => OperationOutcomeMapper.FromDto(nullWarning), Throws.ArgumentException);
    }

    [Test]
    public void Constructors_RejectNullArguments()
    {
        Assert.That(() => new OperationSucceeded<string>(null!, "ok", [], new Dictionary<string, string>()), Throws.ArgumentNullException);
        Assert.That(() => new OperationSucceeded<string>("v", null!, [], new Dictionary<string, string>()), Throws.ArgumentNullException);
        Assert.That(() => new OperationSucceeded<string>("v", "ok", null!, new Dictionary<string, string>()), Throws.ArgumentNullException);
        Assert.That(() => new OperationSucceeded<string>("v", "ok", [], null!), Throws.ArgumentNullException);

        Assert.That(() => new OperationInvalid(null!, [Issue(null, null, "x")], [], new Dictionary<string, string>()), Throws.ArgumentNullException);
        Assert.That(() => new OperationInvalid("m", null!, [], new Dictionary<string, string>()), Throws.ArgumentNullException);

        Assert.That(() => new OperationFailed(null!, [], new Dictionary<string, string>()), Throws.ArgumentNullException);
        Assert.That(() => new OperationFailed("m", null!, new Dictionary<string, string>()), Throws.ArgumentNullException);
        Assert.That(() => new OperationFailed("m", [], null!), Throws.ArgumentNullException);
    }

    [Test]
    public void OperationInvalid_RequiresAtLeastOneIssue()
    {
        Assert.That(() => new OperationInvalid("m", [], [], new Dictionary<string, string>()), Throws.ArgumentException);
    }

    [Test]
    public void ErrorsAndWarningsAndMetadata_arePreservedThroughMapping()
    {
        var dto = new ApiOperationResult<string>
        {
            Success = false,
            Message = "Invalid show",
            Errors =
            [
                Issue("title", "required", "Title is required."),
                Issue("slug", null, "Slug is taken.")
            ],
            Warnings = ["Using fallback sorting.", "Trimmed whitespace."],
            Metadata = new Dictionary<string, string> { ["operation"] = "save-show", ["trace"] = "abc" }
        };

        var outcome = OperationOutcomeMapper.FromDto(dto);
        var invalid = AsInvalid(outcome);
        Assert.That(invalid.Message, Is.EqualTo("Invalid show"));
        Assert.That(invalid.Errors, Has.Count.EqualTo(2));
        Assert.That(invalid.Errors[0].Field, Is.EqualTo("title"));
        Assert.That(invalid.Errors[0].Message, Is.EqualTo("Title is required."));
        Assert.That(invalid.Errors[0].Metadata["source"], Is.EqualTo("test"));
        Assert.That(invalid.Errors[1].Code, Is.Null);
        Assert.That(invalid.Warnings, Is.EqualTo(BothWarnings));
        Assert.That(invalid.Metadata["trace"], Is.EqualTo("abc"));

        var back = OperationOutcomeMapper.ToDto(outcome);
        Assert.That(back.Success, Is.False);
        Assert.That(back.Message, Is.EqualTo("Invalid show"));
        Assert.That(back.Errors, Has.Count.EqualTo(2));
        Assert.That(back.Errors[1].Message, Is.EqualTo("Slug is taken."));
        Assert.That(back.Warnings, Is.EqualTo(BothWarnings));
        Assert.That(back.Metadata["operation"], Is.EqualTo("save-show"));
    }

    [Test]
    public void FailedOutcome_PreservesWarningsAndMetadataWithoutErrors()
    {
        var dto = new ApiOperationResult<string>
        {
            Success = false,
            Message = "Backend unavailable",
            Warnings = ["Retry later."],
            Metadata = new Dictionary<string, string> { ["retryAfter"] = "30" }
        };

        var outcome = OperationOutcomeMapper.FromDto(dto);
        var failed = AsFailed(outcome);
        Assert.That(failed.Message, Is.EqualTo("Backend unavailable"));
        Assert.That(failed.Warnings, Is.EqualTo(RetryWarning));
        Assert.That(failed.Metadata["retryAfter"], Is.EqualTo("30"));

        var back = OperationOutcomeMapper.ToDto(outcome);
        Assert.That(back.Errors, Is.Empty);
        Assert.That(back.Value, Is.Null);
        Assert.That(back.Metadata["retryAfter"], Is.EqualTo("30"));
    }

    [Test]
    public void UnknownErrorCodes_arePassedThroughVerbatim()
    {
        const string vendorCode = "vendor.ACME:Show/Rule-#17 ";
        var dto = new ApiOperationResult<string>
        {
            Success = false,
            Errors = [Issue("title", vendorCode, "Unrecognized rule.")]
        };

        var outcome = OperationOutcomeMapper.FromDto(dto);
        var invalid = AsInvalid(outcome);
        Assert.That(invalid.Errors[0].Code, Is.EqualTo(vendorCode));

        var back = OperationOutcomeMapper.ToDto(outcome);
        Assert.That(back.Errors[0].Code, Is.EqualTo(vendorCode));
    }

    [Test]
    public void SnapshotIsolatesCasesFromLaterMutationOfSource()
    {
        var warnings = new List<string> { "first" };
        var succeeded = new OperationSucceeded<string>("v", "ok", warnings, new Dictionary<string, string>());

        warnings.Add("second");

        Assert.That(succeeded.Warnings, Is.EqualTo(FirstWarning));
    }

    [Test]
    public void FromDto_IssueMetadata_IsSnapshotted()
    {
        var source = new Dictionary<string, string> { ["k"] = "v" };
        var dto = new ApiOperationResult<string>
        {
            Success = false,
            Errors = [new ApiValidationIssue { Message = "bad", Metadata = source }]
        };

        var outcome = OperationOutcomeMapper.FromDto(dto);
        source["k"] = "changed";
        source["added"] = "x";

        Assert.That(outcome.Value, Is.InstanceOf<OperationInvalid>());
        var invalid = (OperationInvalid)outcome.Value!;
        Assert.That(invalid.Errors[0].Metadata, Is.EqualTo(new Dictionary<string, string> { ["k"] = "v" }));
        var roundTripped = OperationOutcomeMapper.ToDto(outcome);
        Assert.That(roundTripped.Errors[0].Metadata, Is.EqualTo(new Dictionary<string, string> { ["k"] = "v" }));
    }

    [Test]
    public void FromDto_IssueWithNullMetadata_IsRejected()
    {
        var dto = new ApiOperationResult<string>
        {
            Success = false,
            Errors = [new ApiValidationIssue { Message = "bad", Metadata = null! }]
        };

        Assert.That(() => OperationOutcomeMapper.FromDto(dto), Throws.ArgumentNullException);
    }

    [Test]
    public void FromDto_IssueMetadataWithNullValue_IsRejected()
    {
        var dto = new ApiOperationResult<string>
        {
            Success = false,
            Errors = [new ApiValidationIssue { Message = "bad", Metadata = new Dictionary<string, string> { ["k"] = null! } }]
        };

        Assert.That(() => OperationOutcomeMapper.FromDto(dto), Throws.ArgumentException);
    }

    [Test]
    public void ToDto_DefaultOutcome_ThrowsArgumentException()
    {
        Assert.That(() => OperationOutcomeMapper.ToDto(default(OperationOutcome<string>)), Throws.ArgumentException);
    }
}
