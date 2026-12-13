using System;
using System.Collections.Generic;
using System.Linq;

namespace PolyhydraGames.Core.Models.Media;

/// <summary>
/// Where an asset's bytes or record can be found. Location is independent of the asset's role.
/// </summary>
public union AssetSource(LocalAssetSource, ProviderAssetSource, RemoteAssetSource);

/// <summary>
/// An asset backed by a local or NAS file path.
/// </summary>
public sealed record LocalAssetSource
{
    public LocalAssetSource(string localPath)
    {
        LocalPath = AssetSourceValidation.RequireText(localPath, nameof(localPath));
    }

    /// <summary>
    /// Non-blank local or NAS path.
    /// </summary>
    public string LocalPath { get; }
}

/// <summary>
/// An asset identified by a provider and that provider's key for the record.
/// </summary>
public sealed record ProviderAssetSource
{
    public ProviderAssetSource(string provider, string providerKey)
    {
        Provider = AssetSourceValidation.RequireText(provider, nameof(provider));
        ProviderKey = AssetSourceValidation.RequireText(providerKey, nameof(providerKey));
    }

    /// <summary>
    /// Non-blank provider name.
    /// </summary>
    public string Provider { get; }

    /// <summary>
    /// Non-blank provider-specific key.
    /// </summary>
    public string ProviderKey { get; }
}

/// <summary>
/// An asset reachable over an absolute HTTP or HTTPS URI.
/// </summary>
public sealed record RemoteAssetSource
{
    public RemoteAssetSource(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri)
        {
            throw new ArgumentException("Remote asset URI must be absolute.", nameof(uri));
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("Remote asset URI must use http or https.", nameof(uri));
        }

        Uri = uri;
    }

    /// <summary>
    /// Absolute HTTP or HTTPS URI.
    /// </summary>
    public Uri Uri { get; }
}

/// <summary>
/// A non-empty, immutable set of asset sources for one pilot role (Poster or Trailer).
/// Multiple locations per role are allowed.
/// </summary>
public sealed record AssetSources
{
    public AssetSources(MediaAssetReferenceKind role, IEnumerable<AssetSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        Role = role switch
        {
            MediaAssetReferenceKind.Poster => role,
            MediaAssetReferenceKind.Trailer => role,
            _ => throw new ArgumentException($"Role '{role}' is not supported; only Poster and Trailer are accepted.", nameof(role)),
        };

        var copy = sources.ToArray();
        if (copy.Length == 0)
        {
            throw new ArgumentException("At least one asset source is required.", nameof(sources));
        }

        if (copy.Any(source => source is null))
        {
            throw new ArgumentNullException(nameof(sources), "Asset sources must not contain null entries.");
        }

        Sources = Array.AsReadOnly(copy);
    }

    /// <summary>
    /// Role these sources serve. Restricted to Poster or Trailer for this pilot.
    /// </summary>
    public MediaAssetReferenceKind Role { get; }

    /// <summary>
    /// Read-only defensive copy of the sources.
    /// </summary>
    public IReadOnlyList<AssetSource> Sources { get; }
}

internal static class AssetSourceValidation
{
    internal static string RequireText(string? value, string paramName)
    {
        ArgumentNullException.ThrowIfNull(value, paramName);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value must not be blank.", paramName);
        }

        return value;
    }
}
