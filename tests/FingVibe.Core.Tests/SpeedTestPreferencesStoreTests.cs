using FingVibe.Core.Storage;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class SpeedTestPreferencesStoreTests
{
    [Fact]
    public void SuppressionIsOptInPersistsAcrossRestartAndCanBeRestored()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"speed-preferences-{Guid.NewGuid():N}.json");
        try
        {
            Assert.False(new SpeedTestPreferencesStore(path).LoadSkipDisclosure());
            new SpeedTestPreferencesStore(path).SaveSkipDisclosure(true);
            Assert.True(new SpeedTestPreferencesStore(path).LoadSkipDisclosure());
            new SpeedTestPreferencesStore(path).SaveSkipDisclosure(false);
            Assert.False(new SpeedTestPreferencesStore(path).LoadSkipDisclosure());
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"skipDisclosure\":\"true\"}")]
    public void InvalidPreferencesNeverSilentlySuppressDisclosure(string content)
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"speed-preferences-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, content);
            Assert.Throws<InvalidDataException>(() => new SpeedTestPreferencesStore(path).LoadSkipDisclosure());
            Assert.Equal(content, File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }
}
