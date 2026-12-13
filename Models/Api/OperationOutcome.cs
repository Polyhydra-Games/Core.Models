using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PolyhydraGames.Core.Models.Api;

/// <summary>
/// Closed outcome of an API operation. Exactly one case applies:
/// <see cref="OperationSucceeded{T}"/> (payload, no errors), <see cref="OperationInvalid"/>
/// (one or more validation issues) or <see cref="OperationFailed"/> (no validation issues, no payload).
/// Map from and to the portable <see cref="ApiOperationResult{T}"/> envelope with
/// <see cref="OperationOutcomeMapper"/>.
/// </summary>
public union OperationOutcome<T>(OperationSucceeded<T>, OperationInvalid, OperationFailed);

/// <summary>
/// Successful operation outcome carrying a non-null payload.
/// </summary>
public sealed record OperationSucceeded<T>
{
    /// <summary>
    /// Creates a successful outcome. Throws <see cref="ArgumentNullException"/> for any null argument.
    /// </summary>
    public OperationSucceeded(T value, string message, IReadOnlyList<string> warnings, IReadOnlyDictionary<string, string> metadata)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
        Message = OperationOutcomeGuards.RequireMessage(message);
        Warnings = OperationOutcomeGuards.SnapshotWarnings(warnings, nameof(warnings));
        Metadata = OperationOutcomeGuards.SnapshotMetadata(metadata, nameof(metadata));
    }

    /// <summary>
    /// Non-null payload returned by the operation.
    /// </summary>
    public T Value { get; }

    /// <summary>
    /// Human-readable summary.
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// Non-fatal warnings.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>
    /// App-specific string metadata.
    /// </summary>
    public IReadOnlyDictionary<string, string> Metadata { get; }
}

/// <summary>
/// Failed operation with one or more validation issues and no payload.
/// </summary>
public sealed record OperationInvalid
{
    /// <summary>
    /// Creates an invalid outcome. Throws <see cref="ArgumentException"/> when <paramref name="errors"/> is empty
    /// (an outcome with no validation issues is <see cref="OperationFailed"/>).
    /// </summary>
    public OperationInvalid(string message, IReadOnlyList<ApiValidationIssue> errors, IReadOnlyList<string> warnings, IReadOnlyDictionary<string, string> metadata)
    {
        Message = OperationOutcomeGuards.RequireMessage(message);
        Errors = OperationOutcomeGuards.SnapshotErrors(errors, nameof(errors));
        if (Errors.Count == 0)
        {
            throw new ArgumentException("An invalid outcome requires at least one validation issue.", nameof(errors));
        }

        Warnings = OperationOutcomeGuards.SnapshotWarnings(warnings, nameof(warnings));
        Metadata = OperationOutcomeGuards.SnapshotMetadata(metadata, nameof(metadata));
    }

    /// <summary>
    /// Human-readable summary.
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// One or more validation issues (never empty).
    /// </summary>
    public IReadOnlyList<ApiValidationIssue> Errors { get; }

    /// <summary>
    /// Non-fatal warnings.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>
    /// App-specific string metadata.
    /// </summary>
    public IReadOnlyDictionary<string, string> Metadata { get; }
}

/// <summary>
/// Failed operation with no validation issues and no payload.
/// </summary>
public sealed record OperationFailed
{
    /// <summary>
    /// Creates a failed outcome.
    /// </summary>
    public OperationFailed(string message, IReadOnlyList<string> warnings, IReadOnlyDictionary<string, string> metadata)
    {
        Message = OperationOutcomeGuards.RequireMessage(message);
        Warnings = OperationOutcomeGuards.SnapshotWarnings(warnings, nameof(warnings));
        Metadata = OperationOutcomeGuards.SnapshotMetadata(metadata, nameof(metadata));
    }

    /// <summary>
    /// Human-readable summary.
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// Non-fatal warnings.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>
    /// App-specific string metadata.
    /// </summary>
    public IReadOnlyDictionary<string, string> Metadata { get; }
}

/// <summary>
/// Static mappers between <see cref="ApiOperationResult{T}"/> and <see cref="OperationOutcome{T}"/>.
/// </summary>
public static class OperationOutcomeMapper
{
    /// <summary>
    /// Maps the portable envelope to a closed outcome. Rejects contradictory envelopes:
    /// success with errors, success without a payload, or failure carrying a populated payload.
    /// Failure with validation issues maps to <see cref="OperationInvalid"/>; without, to <see cref="OperationFailed"/>.
    /// Error codes are passed through verbatim.
    /// </summary>
    public static OperationOutcome<T> FromDto<T>(ApiOperationResult<T> result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var message = OperationOutcomeGuards.RequireMessage(result.Message);
        var errors = result.Errors;
        ArgumentNullException.ThrowIfNull(errors);

        if (result.Success)
        {
            if (errors.Count > 0)
            {
                throw new ArgumentException("Contradictory envelope: success must not carry validation errors.", nameof(result));
            }

            if (result.Value is null)
            {
                throw new ArgumentException("Contradictory envelope: success requires a non-null payload.", nameof(result));
            }

            return new OperationSucceeded<T>(result.Value, message, result.Warnings, result.Metadata);
        }

        if (result.Value is not null && !EqualityComparer<T>.Default.Equals(result.Value, default))
        {
            throw new ArgumentException("Contradictory envelope: failure must not carry a populated payload.", nameof(result));
        }

        if (errors.Count > 0)
        {
            return new OperationInvalid(message, errors, result.Warnings, result.Metadata);
        }

        return new OperationFailed(message, result.Warnings, result.Metadata);
    }

    /// <summary>
    /// Maps a closed outcome back to the portable envelope, preserving message, errors, warnings and metadata.
    /// </summary>
    public static ApiOperationResult<T> ToDto<T>(OperationOutcome<T> outcome) => outcome switch
    {
        OperationSucceeded<T> succeeded => new ApiOperationResult<T>
        {
            Success = true,
            Message = succeeded.Message,
            Value = succeeded.Value,
            Errors = [],
            Warnings = succeeded.Warnings,
            Metadata = succeeded.Metadata
        },
        OperationInvalid invalid => new ApiOperationResult<T>
        {
            Success = false,
            Message = invalid.Message,
            Value = default,
            Errors = invalid.Errors,
            Warnings = invalid.Warnings,
            Metadata = invalid.Metadata
        },
        OperationFailed failed => new ApiOperationResult<T>
        {
            Success = false,
            Message = failed.Message,
            Value = default,
            Errors = [],
            Warnings = failed.Warnings,
            Metadata = failed.Metadata
        },
        _ => throw new ArgumentException("Outcome has no case (default union value).", nameof(outcome))
    };
}

/// <summary>
/// Shared null and entry validation used by the outcome cases and mapper.
/// </summary>
internal static class OperationOutcomeGuards
{
    internal static string RequireMessage(string? message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message;
    }

    internal static IReadOnlyList<ApiValidationIssue> SnapshotErrors(IReadOnlyList<ApiValidationIssue>? errors, string paramName)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var copy = new ApiValidationIssue[errors.Count];
        for (var i = 0; i < errors.Count; i++)
        {
            var issue = errors[i];
            if (issue is null)
            {
                throw new ArgumentException("Validation issue entries must not be null.", paramName);
            }

            ArgumentNullException.ThrowIfNull(issue.Message);
            copy[i] = issue with { Metadata = SnapshotMetadata(issue.Metadata, paramName) };
        }

        return Array.AsReadOnly(copy);
    }

    internal static IReadOnlyList<string> SnapshotWarnings(IReadOnlyList<string>? warnings, string paramName)
    {
        ArgumentNullException.ThrowIfNull(warnings);
        var copy = new string[warnings.Count];
        for (var i = 0; i < warnings.Count; i++)
        {
            var warning = warnings[i];
            if (warning is null)
            {
                throw new ArgumentException("Warning entries must not be null.", paramName);
            }

            copy[i] = warning;
        }

        return Array.AsReadOnly(copy);
    }

    internal static IReadOnlyDictionary<string, string> SnapshotMetadata(IReadOnlyDictionary<string, string>? metadata, string paramName)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        var copy = new Dictionary<string, string>(metadata.Count);
        foreach (var pair in metadata)
        {
            if (pair.Key is null || pair.Value is null)
            {
                throw new ArgumentException("Metadata keys and values must not be null.", paramName);
            }

            copy[pair.Key] = pair.Value;
        }

        return new ReadOnlyDictionary<string, string>(copy);
    }
}