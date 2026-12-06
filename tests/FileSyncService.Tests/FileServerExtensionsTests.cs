using FileSyncService.Extensions;
using Xunit;

namespace FileSyncService.Tests;

public class FileServerExtensionsTests
{
    [Fact]
    public void NormalizePath_EmptyString_ReturnsBaseDirectory()
    {
        var result = FileServerExtensions.NormalizePath("");
        Assert.Equal(AppContext.BaseDirectory, result);
    }

    [Fact]
    public void NormalizePath_NullString_ReturnsBaseDirectory()
    {
        var result = FileServerExtensions.NormalizePath(null!);
        Assert.Equal(AppContext.BaseDirectory, result);
    }

    [Fact]
    public void NormalizePath_WhitespaceString_ReturnsBaseDirectory()
    {
        var result = FileServerExtensions.NormalizePath("   ");
        Assert.Equal(AppContext.BaseDirectory, result);
    }

    [Fact]
    public void NormalizePath_AbsolutePath_ReturnsSamePath()
    {
        var path = Path.GetTempPath() + "absolute";
        var result = FileServerExtensions.NormalizePath(path);
        Assert.Equal(path, result);
    }

    [Fact]
    public void NormalizePath_RootAbsolute_ReturnsSame()
    {
        var result = FileServerExtensions.NormalizePath("/");
        Assert.Equal("/", result);
    }

    [Fact]
    public void NormalizePath_RelativePath_CombinesWithBaseDirectory()
    {
        var result = FileServerExtensions.NormalizePath("sub/dir");
        var expected = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "sub/dir"));
        Assert.Equal(expected, result);
    }

    [Fact]
    public void NormalizePath_RelativeSingleSegment_CombinesWithBaseDirectory()
    {
        var result = FileServerExtensions.NormalizePath("myfile.txt");
        var expected = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "myfile.txt"));
        Assert.Equal(expected, result);
    }

    [Fact]
    public void NormalizePath_TrailingSlash_ResolvesSameAsWithout()
    {
        var withSlash = FileServerExtensions.NormalizePath("sub/");
        var withoutSlash = FileServerExtensions.NormalizePath("sub");
        Assert.Equal(withoutSlash, withSlash);
    }

    [Fact]
    public void NormalizePath_DotDot_IsResolved()
    {
        var result = FileServerExtensions.NormalizePath("../up");
        Assert.DoesNotContain("..", result);
    }

    [Fact]
    public void NormalizePath_DoesNotContain_BaseDirectory_PrefixForAbsolute()
    {
        // Absolute path should not be re-prefixed
        var abs = "/data/files";
        var result = FileServerExtensions.NormalizePath(abs);
        Assert.Equal(abs, result);
    }
}
