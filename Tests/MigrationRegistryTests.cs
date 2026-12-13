using System.Text.Json;
using NUnit.Framework;
using PolyhydraGames.Core.Interfaces;
using PolyhydraGames.Core.Models.Api;

namespace PolyhydraGames.Core.Models.Tests;

/// <summary>One row of docs/migrations/core-v4.json.</summary>
public sealed record MigrationEntry(
    string? OldPackage,
    string? OldVersion,
    string? OldType,
    string? Action,
    string? NewPackage,
    string? NewVersion,
    string? NewType,
    string? Guidance);

/// <summary>Top-level migration document.</summary>
public sealed record MigrationDocument(int SchemaVersion, List<MigrationEntry?>? Entries);

/// <summary>Outcome of looking up a destination type.</summary>
public enum DestinationResolution
{
    /// <summary>The type exists as a public exported type in a verifiable assembly.</summary>
    Resolved,

    /// <summary>The package is verifiable here but the type does not exist (or arity differs).</summary>
    NotFound,

    /// <summary>The destination package is not available to this test project, so it cannot be checked.</summary>
    NotVerifiable,
}

/// <summary>Validation output: hard errors plus destinations that could not be checked locally.</summary>
public sealed record MigrationValidationResult(IReadOnlyList<string> Errors, IReadOnlyList<string> Unverified);

/// <summary>
/// Validates a migration document. Destination lookups are injected so fixtures can be checked
/// without touching the real assembly.
/// </summary>
public static class MigrationRegistryValidator
{
    /// <summary>Package name used by entries whose destination is this repository.</summary>
    public const string RepoPackage = "PolyhydraGames.Core.Models";

    /// <summary>NuGet id of the Interfaces package referenced (transitively) by the Models project.</summary>
    public const string InterfacesPackage = "PolyhydraGames.Core.Interfaces";

    /// <summary>Version of this repository (VersionPrefix in Models/PolyhydraGames.Core.Models.csproj).</summary>
    public const string RepoVersion = "4.0.0";

    private static readonly HashSet<string> AllowedActions = new(StringComparer.Ordinal)
    {
        "unchanged", "replace", "remove", "manual",
    };

    public static MigrationValidationResult Validate(
        MigrationDocument document,
        Func<string, string, string, DestinationResolution> resolve)
    {
        var errors = new List<string>();
        var unverified = new List<string>();

        if (document.SchemaVersion != 1)
        {
            errors.Add($"unsupported schemaVersion {document.SchemaVersion}; expected 1");
        }

        if (document.Entries is null || document.Entries.Count == 0)
        {
            errors.Add("entries is missing or empty");
            return new MigrationValidationResult(errors, unverified);
        }

        var entries = new List<MigrationEntry>();
        foreach (var entry in document.Entries)
        {
            if (entry is null)
            {
                errors.Add("null entry in entries array");
            }
            else
            {
                entries.Add(entry);
            }
        }

        var seenSources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in entries)
        {
            var label = Describe(e);

            var missing = MissingRequiredFields(e);
            if (missing.Count > 0)
            {
                errors.Add($"{label}: required field(s) missing: {string.Join(", ", missing)}");
            }

            if (!Blank(e.Action) && !AllowedActions.Contains(e.Action!))
            {
                errors.Add($"{label}: unknown action '{e.Action}'");
            }

            var sourceKey = $"{e.OldPackage}|{e.OldVersion}|{e.OldType}";
            if (!seenSources.Add(sourceKey))
            {
                errors.Add($"{label}: duplicate source (same oldPackage, oldVersion and oldType)");
            }

            if (e.Action == "remove")
            {
                if (Blank(e.Guidance))
                {
                    errors.Add($"{label}: uncovered removal (no guidance recording the removal reason)");
                }
            }
            else if (!Blank(e.Action) && Blank(e.NewType))
            {
                errors.Add($"{label}: newType is required for action '{e.Action}'");
            }

            if (e.Action == "unchanged" && !Blank(e.NewType) && e.NewType != e.OldType)
            {
                errors.Add($"{label}: unchanged entry must keep the same type name");
            }

            if (!Blank(e.NewType) && !Blank(e.NewPackage) && !Blank(e.NewVersion))
            {
                switch (resolve(e.NewPackage!, e.NewVersion!, e.NewType!))
                {
                    case DestinationResolution.Resolved:
                        break;
                    case DestinationResolution.NotFound:
                        errors.Add($"{label}: missing destination {e.NewPackage} {e.NewVersion} {e.NewType}");
                        break;
                    case DestinationResolution.NotVerifiable:
                        unverified.Add($"{e.NewPackage}@{e.NewVersion} {e.NewType}");
                        break;
                }
            }
        }

        // Ambiguous simple names: the same arity-qualified simple name mapped to different full names.
        foreach (var group in entries
                     .Where(e => !Blank(e.NewType))
                     .GroupBy(e => SimpleName(e.NewType!), StringComparer.Ordinal))
        {
            var distinct = group.Select(e => e.NewType!).Distinct(StringComparer.Ordinal).ToList();
            if (distinct.Count > 1)
            {
                errors.Add($"ambiguous simple name '{group.Key}' maps to: {string.Join(", ", distinct)}");
            }
        }

        return new MigrationValidationResult(errors, unverified);
    }

    /// <summary>
    /// Resolves destinations against the assemblies this test project actually references: the Models
    /// assembly for the repo package and the referenced Interfaces assembly for the Interfaces package.
    /// Matching is exact on full metadata name (including arity suffix) and requires a public type.
    /// Any other package id (including abbreviated ids) is NotVerifiable.
    /// </summary>
    public static DestinationResolution ResolveRepoDestination(string package, string version, string fullName)
    {
        if (version != RepoVersion)
        {
            return DestinationResolution.NotVerifiable;
        }

        var assembly = package switch
        {
            RepoPackage => typeof(ApiOperationResult).Assembly,
            InterfacesPackage => typeof(INavigatorAsync).Assembly,
            _ => null,
        };
        if (assembly is null || assembly.GetName().Version?.Major != Version.Parse(version).Major)
        {
            return DestinationResolution.NotVerifiable;
        }

        var type = assembly.GetType(fullName, throwOnError: false, ignoreCase: false);
        return type is { IsPublic: true } && type.FullName == fullName
            ? DestinationResolution.Resolved
            : DestinationResolution.NotFound;
    }

    /// <summary>Simple name keeps the generic arity suffix, e.g. "ApiOperationResult`1".</summary>
    public static string SimpleName(string fullName)
    {
        return fullName.Substring(fullName.LastIndexOf('.') + 1);
    }

    private static List<string> MissingRequiredFields(MigrationEntry e)
    {
        var missing = new List<string>();
        if (Blank(e.OldPackage)) missing.Add("oldPackage");
        if (Blank(e.OldVersion)) missing.Add("oldVersion");
        if (Blank(e.OldType)) missing.Add("oldType");
        if (Blank(e.Action)) missing.Add("action");
        if (Blank(e.NewPackage)) missing.Add("newPackage");
        if (Blank(e.NewVersion)) missing.Add("newVersion");
        if (Blank(e.Guidance)) missing.Add("guidance");
        return missing;
    }

    private static string Describe(MigrationEntry e) => $"{e.OldPackage} {e.OldVersion} {e.OldType} ({e.Action})";

    private static bool Blank(string? value) => string.IsNullOrWhiteSpace(value);
}

public class MigrationRegistryTests
{
    private const string DocRelativePath = "docs/migrations/core-v4.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly string[] ExpectedDestinations =
    [
        "PolyhydraGames.Core.Models.Api.ApiOperationResult",
        "PolyhydraGames.Core.Models.Api.ApiOperationResult`1",
        "PolyhydraGames.Core.Models.Media.MediaKind",
        "PolyhydraGames.Core.Interfaces.INavigatorAsync",
        "PolyhydraGames.Core.Interfaces.IInitializeAsync",
        "PolyhydraGames.Core.Interfaces.IInitializeDataSourceAsync`1",
    ];

    private const string ApiResultName = "PolyhydraGames.Core.Models.Api.ApiOperationResult";
    private const string ApiResultOfTName = "PolyhydraGames.Core.Models.Api.ApiOperationResult`1";

    [Test]
    public void RealDocument_PassesValidation()
    {
        var result = Run(LoadRealDocument());

        Assert.That(result.Errors, Is.Empty);
    }

    [Test]
    public void RealDocument_HasNoUnverifiedDestinations_AndAllSixResolve()
    {
        var document = LoadRealDocument();
        var result = Run(document);

        Assert.That(result.Unverified, Is.Empty);
        Assert.That(document.Entries, Has.Count.EqualTo(6));
        var entries = document.Entries!.Select(e => e!).ToList();
        Assert.That(entries.Select(e => e.NewType), Is.EquivalentTo(ExpectedDestinations));
        foreach (var e in entries)
        {
            Assert.That(
                MigrationRegistryValidator.ResolveRepoDestination(e.NewPackage!, e.NewVersion!, e.NewType!),
                Is.EqualTo(DestinationResolution.Resolved),
                e.NewType);
        }
    }

    [TestCase("PolyhydraGames.Core.Interfaces.INavigatorAsync", DestinationResolution.Resolved)]
    [TestCase("PolyhydraGames.Core.Interfaces.IInitializeAsync", DestinationResolution.Resolved)]
    [TestCase("PolyhydraGames.Core.Interfaces.IInitializeDataSourceAsync`1", DestinationResolution.Resolved)]
    [TestCase("PolyhydraGames.Core.Interfaces.IInitializeDataSourceAsync", DestinationResolution.NotFound)]
    [TestCase("PolyhydraGames.Core.Interfaces.IInitializeDataSourceAsync`2", DestinationResolution.NotFound)]
    [TestCase("PolyhydraGames.Core.Interfaces.NoSuchAsync", DestinationResolution.NotFound)]
    public void ResolveInterfacesDestination_ChecksNameAndArity(string fullName, DestinationResolution expected)
    {
        Assert.That(MigrationRegistryValidator.ResolveRepoDestination("PolyhydraGames.Core.Interfaces", "4.0.0", fullName), Is.EqualTo(expected));
    }

    [Test]
    public void BadInterfacesDestination_IsRejected()
    {
        var result = Run(Doc(Valid(
            oldPackage: "PolyhydraGames.Core.Interfaces",
            oldVersion: "2.0.0.47",
            oldType: "PolyhydraGames.Core.Interfaces.INavigator",
            action: "manual",
            newPackage: "PolyhydraGames.Core.Interfaces",
            newType: "PolyhydraGames.Core.Interfaces.NoSuchAsync")));

        Assert.That(result.Errors, Has.Some.Contains("missing destination"));
    }

    [Test]
    public void WrongArityInterfacesDestination_IsRejected()
    {
        var result = Run(Doc(Valid(
            oldPackage: "PolyhydraGames.Core.Interfaces",
            oldVersion: "2.0.0.47",
            oldType: "PolyhydraGames.Core.Interfaces.IInitializeDataSource`1",
            action: "manual",
            newPackage: "PolyhydraGames.Core.Interfaces",
            newType: "PolyhydraGames.Core.Interfaces.IInitializeDataSourceAsync")));

        Assert.That(result.Errors, Has.Some.Contains("missing destination"));
    }

    [TestCase("Core.Models")]
    [TestCase("Core.Interfaces")]
    public void AbbreviatedPackageIds_AreNotVerifiable(string package)
    {
        Assert.That(
            MigrationRegistryValidator.ResolveRepoDestination(package, "4.0.0", "PolyhydraGames.Core.Models.Api.ApiOperationResult"),
            Is.EqualTo(DestinationResolution.NotVerifiable));

        var result = Run(Doc(Valid(newPackage: package)));
        Assert.That(result.Unverified, Is.Not.Empty);
    }

    [TestCase("PolyhydraGames.Core.Models.Api.ApiOperationResult", DestinationResolution.Resolved)]
    [TestCase("PolyhydraGames.Core.Models.Api.ApiOperationResult`1", DestinationResolution.Resolved)]
    [TestCase("PolyhydraGames.Core.Models.Media.MediaKind", DestinationResolution.Resolved)]
    [TestCase("PolyhydraGames.Core.Models.Api.ApiOperationResult`2", DestinationResolution.NotFound)]
    [TestCase("PolyhydraGames.Core.Models.Api.ApiOperationResult`1x", DestinationResolution.NotFound)]
    [TestCase("PolyhydraGames.Core.Models.Api.DoesNotExist", DestinationResolution.NotFound)]
    public void ResolveRepoDestination_ChecksNameAndArity(string fullName, DestinationResolution expected)
    {
        Assert.That(MigrationRegistryValidator.ResolveRepoDestination("PolyhydraGames.Core.Models", "4.0.0", fullName), Is.EqualTo(expected));
    }

    [Test]
    public void ValidDocument_Fixture_IsAccepted()
    {
        var result = Run(Doc(Valid()));

        Assert.That(result.Errors, Is.Empty);
    }

    [Test]
    public void MissingDestination_IsRejected()
    {
        var result = Run(Doc(Valid(action: "replace", newType: "PolyhydraGames.Core.Models.Api.DoesNotExist")));

        Assert.That(result.Errors, Has.Some.Contains("missing destination"));
    }

    [Test]
    public void ArityMismatchDestination_IsRejected()
    {
        var result = Run(Doc(Valid(oldType: ApiResultOfTName, action: "replace", newType: "PolyhydraGames.Core.Models.Api.ApiOperationResult`2")));

        Assert.That(result.Errors, Has.Some.Contains("missing destination"));
    }

    [Test]
    public void DuplicateSource_IsRejected()
    {
        var result = Run(Doc(Valid(), Valid()));

        Assert.That(result.Errors, Has.Some.Contains("duplicate source"));
    }

    [Test]
    public void AmbiguousSimpleName_IsRejected()
    {
        var result = Run(Doc(
            Valid(),
            Valid(
                oldType: "PolyhydraGames.Core.Interfaces.ApiOperationResult",
                action: "manual",
                newPackage: "PolyhydraGames.Core.Interfaces",
                newType: "PolyhydraGames.Core.Interfaces.ApiOperationResult")));

        Assert.That(result.Errors, Has.Some.Contains("ambiguous simple name 'ApiOperationResult'"));
    }

    [Test]
    public void UncoveredRemoval_IsRejected()
    {
        var result = Run(Doc(Valid(action: "remove", newType: null, guidance: "  ")));

        Assert.That(result.Errors, Has.Some.Contains("uncovered removal"));
    }

    [Test]
    public void CoveredRemoval_WithoutDestination_IsAccepted()
    {
        var result = Run(Doc(Valid(action: "remove", newType: null, guidance: "Removed in 4.0.0; no replacement.")));

        Assert.That(result.Errors, Is.Empty);
    }

    [Test]
    public void UnknownAction_IsRejected()
    {
        var result = Run(Doc(Valid(action: "rename")));

        Assert.That(result.Errors, Has.Some.Contains("unknown action 'rename'"));
    }

    [Test]
    public void UnsupportedSchemaVersion_IsRejected()
    {
        var result = MigrationRegistryValidator.Validate(
            new MigrationDocument(2, new List<MigrationEntry?> { Valid() }),
            MigrationRegistryValidator.ResolveRepoDestination);

        Assert.That(result.Errors, Has.Some.Contains("schemaVersion"));
    }

    [Test]
    public void SameTypeFromDifferentOldVersion_IsNotDuplicate()
    {
        // Same type name from a different old version is a different source, not a duplicate.
        var result = Run(Doc(Valid(), Valid(oldVersion: "2.0.0.1")));

        Assert.That(result.Errors, Is.Empty);
    }

    private static MigrationValidationResult Run(MigrationDocument document) =>
        MigrationRegistryValidator.Validate(document, MigrationRegistryValidator.ResolveRepoDestination);

    private static MigrationDocument Doc(params MigrationEntry?[] entries) =>
        new(1, entries.ToList());

    private static MigrationEntry Valid(
        string oldPackage = "PolyhydraGames.Core.Models",
        string oldVersion = "3.0.0.17",
        string oldType = ApiResultName,
        string action = "unchanged",
        string newPackage = "PolyhydraGames.Core.Models",
        string? newType = ApiResultName,
        string? guidance = "Fixture guidance.") =>
        new(oldPackage, oldVersion, oldType, action, newPackage, "4.0.0", newType, guidance);

    private static MigrationDocument LoadRealDocument()
    {
        var path = FindUpwards(DocRelativePath);
        var json = File.ReadAllText(path);
        var document = JsonSerializer.Deserialize<MigrationDocument>(json, JsonOptions);
        Assert.That(document, Is.Not.Null, $"'{path}' deserialized to null.");
        return document!;
    }

    private static string FindUpwards(string relativePath)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(
            $"Could not find '{relativePath}' walking up from '{AppContext.BaseDirectory}'.", relativePath);
    }
}
