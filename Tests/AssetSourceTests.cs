using System;
using System.Collections.Generic;
using NUnit.Framework;
using PolyhydraGames.Core.Models.Media;

namespace PolyhydraGames.Core.Models.Tests;

public class AssetSourceTests
{
    private static string Describe(AssetSource source) => source switch
    {
        LocalAssetSource local => "local:" + local.LocalPath,
        ProviderAssetSource provider => "provider:" + provider.Provider + "/" + provider.ProviderKey,
        RemoteAssetSource remote => "remote:" + remote.Uri.AbsoluteUri,
    };

    [Test]
    public void Switch_CoversEveryUnionCase()
    {
        AssetSource local = new LocalAssetSource("/nas/posters/poster.jpg");
        AssetSource provider = new ProviderAssetSource("tmdb", "603");
        AssetSource remote = new RemoteAssetSource(new Uri("https://cdn.example.com/trailer.mp4"));

        Assert.Multiple(() =>
        {
            Assert.That(Describe(local), Is.EqualTo("local:/nas/posters/poster.jpg"));
            Assert.That(Describe(provider), Is.EqualTo("provider:tmdb/603"));
            Assert.That(Describe(remote), Is.EqualTo("remote:https://cdn.example.com/trailer.mp4"));
        });
    }

    [Test]
    public void AssetSources_AllowsMultipleLocationsPerRole()
    {
        var sources = new AssetSources(
            MediaAssetReferenceKind.Poster,
            new AssetSource[]
            {
                new LocalAssetSource("/nas/posters/a.jpg"),
                new ProviderAssetSource("tmdb", "603"),
                new RemoteAssetSource(new Uri("http://img.example.com/a.jpg")),
            });

        Assert.Multiple(() =>
        {
            Assert.That(sources.Role, Is.EqualTo(MediaAssetReferenceKind.Poster));
            Assert.That(sources.Sources, Has.Count.EqualTo(3));
            Assert.That(Describe(sources.Sources[0]), Does.StartWith("local:"));
            Assert.That(Describe(sources.Sources[1]), Does.StartWith("provider:"));
            Assert.That(Describe(sources.Sources[2]), Does.StartWith("remote:"));
        });
    }

    [Test]
    public void AssetSources_RoleIsIndependentOfLocation()
    {
        AssetSource shared = new LocalAssetSource("/nas/video/clip.mp4");

        var poster = new AssetSources(MediaAssetReferenceKind.Poster, new[] { shared });
        var trailer = new AssetSources(MediaAssetReferenceKind.Trailer, new[] { shared });

        Assert.Multiple(() =>
        {
            Assert.That(poster.Role, Is.EqualTo(MediaAssetReferenceKind.Poster));
            Assert.That(trailer.Role, Is.EqualTo(MediaAssetReferenceKind.Trailer));
            Assert.That(Describe(poster.Sources[0]), Is.EqualTo(Describe(trailer.Sources[0])));
        });
    }

    [Test]
    public void AssetSources_CopiesInputSoLaterMutationDoesNotLeak()
    {
        var input = new List<AssetSource> { new LocalAssetSource("/nas/a.jpg") };

        var sources = new AssetSources(MediaAssetReferenceKind.Poster, input);
        input.Add(new ProviderAssetSource("tmdb", "1"));

        Assert.That(sources.Sources, Has.Count.EqualTo(1));
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("\t")]
    public void LocalAssetSource_RejectsBlankPath(string path)
    {
        Assert.That(() => new LocalAssetSource(path), Throws.ArgumentException);
    }

    [Test]
    public void LocalAssetSource_RejectsNullPath()
    {
        Assert.That(() => new LocalAssetSource(null!), Throws.ArgumentNullException);
    }

    [TestCase("", "603")]
    [TestCase("  ", "603")]
    [TestCase("tmdb", "")]
    [TestCase("tmdb", "   ")]
    public void ProviderAssetSource_RejectsBlankProviderOrKey(string provider, string key)
    {
        Assert.That(() => new ProviderAssetSource(provider, key), Throws.ArgumentException);
    }

    [Test]
    public void ProviderAssetSource_RejectsNullProviderOrKey()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ProviderAssetSource(null!, "603"), Throws.ArgumentNullException);
            Assert.That(() => new ProviderAssetSource("tmdb", null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void RemoteAssetSource_RejectsNullUri()
    {
        Assert.That(() => new RemoteAssetSource(null!), Throws.ArgumentNullException);
    }

    [TestCase("/relative/poster.jpg")]
    [TestCase("poster.jpg")]
    public void RemoteAssetSource_RejectsRelativeUri(string relative)
    {
        Assert.That(() => new RemoteAssetSource(new Uri(relative, UriKind.Relative)), Throws.ArgumentException);
    }

    [TestCase("ftp://example.com/poster.jpg")]
    [TestCase("file:///nas/poster.jpg")]
    public void RemoteAssetSource_RejectsNonHttpSchemes(string absolute)
    {
        Assert.That(() => new RemoteAssetSource(new Uri(absolute)), Throws.ArgumentException);
    }

    [TestCase("https://example.com/poster.jpg")]
    [TestCase("http://example.com/poster.jpg")]
    public void RemoteAssetSource_AcceptsAbsoluteHttpAndHttps(string absolute)
    {
        var source = new RemoteAssetSource(new Uri(absolute));

        Assert.That(source.Uri.AbsoluteUri, Is.EqualTo(new Uri(absolute).AbsoluteUri));
    }

    [Test]
    public void AssetSources_RejectsNullSourcesList()
    {
        Assert.That(() => new AssetSources(MediaAssetReferenceKind.Poster, null!), Throws.ArgumentNullException);
    }

    [Test]
    public void AssetSources_RejectsEmptySourcesList()
    {
        Assert.That(() => new AssetSources(MediaAssetReferenceKind.Trailer, Array.Empty<AssetSource>()), Throws.ArgumentException);
    }

    [Test]
    public void AssetSources_RejectsNullEntry()
    {
        var withNull = new AssetSource[] { new LocalAssetSource("/nas/a.jpg"), default };

        Assert.That(() => new AssetSources(MediaAssetReferenceKind.Poster, withNull), Throws.ArgumentNullException);
    }

    [TestCase(MediaAssetReferenceKind.Poster)]
    [TestCase(MediaAssetReferenceKind.Trailer)]
    public void AssetSources_AcceptsPosterAndTrailerRoles(MediaAssetReferenceKind role)
    {
        var sources = new AssetSources(role, new AssetSource[] { new LocalAssetSource("/nas/a.jpg") });

        Assert.That(sources.Role, Is.EqualTo(role));
    }

    [Test]
    public void AssetSources_RejectsEveryLegacyRoleExceptPosterAndTrailer()
    {
        var source = new AssetSource[] { new LocalAssetSource("/nas/a.jpg") };

        foreach (MediaAssetReferenceKind kind in Enum.GetValues<MediaAssetReferenceKind>())
        {
            if (kind is MediaAssetReferenceKind.Poster or MediaAssetReferenceKind.Trailer)
            {
                continue;
            }

            Assert.That(() => new AssetSources(kind, source), Throws.ArgumentException, $"Role {kind} should be rejected");
        }
    }
}
