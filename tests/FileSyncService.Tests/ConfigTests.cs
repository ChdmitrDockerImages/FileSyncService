using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using Xunit;

namespace FileSyncService.Tests;

public class ConfigTests
{
    private static FileSyncConfig Deserialize(string yaml) =>
        new DeserializerBuilder()
            .WithNamingConvention(UnderscoredNamingConvention.Instance)
            .Build()
            .Deserialize<FileSyncConfig>(yaml)
            ?? throw new InvalidOperationException("null");

    [Fact]
    public void Deserialize_FullConfig_ReturnsAllFields()
    {
        const string yaml = """
            config:
              log:
                path: /tmp/test.log
                rotation:
                  max_size_mb: 20
                  max_files: 3
              auth:
                - username: admin
                  password: secret
              https:
                port: 9090
                cert_path_public: /cert/pub.crt
                cert_path_private: /cert/priv.key
              sync:
                schedule:
                  - "0 * * * * *"
            files:
              private: /data/private
              public: /data/public
              mirror:
                base_path: /data/mirror
                data:
                  category1:
                    file1.txt: https://example.com/file1.txt
                    file2.txt: https://example.com/file2.txt
            """;

        var cfg = Deserialize(yaml);

        Assert.Equal("/tmp/test.log", cfg.Config.Log.Path);
        Assert.Equal(20, cfg.Config.Log.Rotation!.MaxSizeMb);
        Assert.Equal(3, cfg.Config.Log.Rotation.MaxFiles);
        Assert.Single(cfg.Config.Auth);
        Assert.Equal("admin", cfg.Config.Auth[0].Username);
        Assert.Equal("secret", cfg.Config.Auth[0].Password);
        Assert.Equal(9090, cfg.Config.Https.Port);
        Assert.Equal("/cert/pub.crt", cfg.Config.Https.CertPathPublic);
        Assert.Equal("/cert/priv.key", cfg.Config.Https.CertPathPrivate);
        Assert.Equal("0 * * * * *", cfg.Config.Sync.Schedule[0]);
        Assert.Equal("/data/private", cfg.Files.Private);
        Assert.Equal("/data/public", cfg.Files.Public);
        Assert.Equal("/data/mirror", cfg.Files.Mirror.BasePath);
        Assert.Single(cfg.Files.Mirror.Data);
        Assert.Equal("https://example.com/file1.txt", cfg.Files.Mirror.Data["category1"]["file1.txt"]);
        Assert.Equal("https://example.com/file2.txt", cfg.Files.Mirror.Data["category1"]["file2.txt"]);
    }

    [Fact]
    public void Deserialize_MultipleAuthEntries_ReturnsAll()
    {
        const string yaml = """
            config:
              auth:
                - username: alice
                  password: pass1
                - username: bob
                  password: pass2
              https:
                port: 8080
              sync:
                schedule: []
            files:
              mirror:
                base_path: /mirror
            """;

        var cfg = Deserialize(yaml);
        Assert.Equal(2, cfg.Config.Auth.Count);
        Assert.Equal("alice", cfg.Config.Auth[0].Username);
        Assert.Equal("bob", cfg.Config.Auth[1].Username);
    }

    [Fact]
    public void Deserialize_EmptyYaml_ReturnsNull()
    {
        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(UnderscoredNamingConvention.Instance)
            .Build();

        var result = deserializer.Deserialize<FileSyncConfig>("");
        Assert.Null(result);
    }

    [Fact]
    public void Deserialize_MissingLogSection_UsesDefaultPath()
    {
        const string yaml = """
            config:
              https:
                port: 8080
              sync:
                schedule: []
            files:
              mirror:
                base_path: /mirror
            """;

        var cfg = Deserialize(yaml);
        Assert.Equal("logs/filesync.log", cfg.Config.Log.Path);
    }

    [Fact]
    public void Deserialize_MissingAuthSection_ReturnsEmptyList()
    {
        const string yaml = """
            config:
              https:
                port: 8080
              sync:
                schedule: []
            files:
              mirror:
                base_path: /mirror
            """;

        var cfg = Deserialize(yaml);
        Assert.Empty(cfg.Config.Auth);
    }

    [Fact]
    public void Deserialize_MissingRotation_UsesDefaults()
    {
        const string yaml = """
            config:
              log:
                path: /tmp/test.log
              https:
                port: 8080
              sync:
                schedule: []
            files:
              mirror:
                base_path: /mirror
            """;

        var cfg = Deserialize(yaml);
        Assert.Null(cfg.Config.Log.Rotation);
    }

    [Fact]
    public void Deserialize_MultipleCronRules_ReturnsAll()
    {
        const string yaml = """
            config:
              https:
                port: 8080
              sync:
                schedule:
                  - "0 * * * * *"
                  - "0 0 4 * * *"
                  - "0 0 */6 * * *"
            files:
              mirror:
                base_path: /mirror
            """;

        var cfg = Deserialize(yaml);
        Assert.Equal(3, cfg.Config.Sync.Schedule.Count);
    }

    [Fact]
    public void Deserialize_MultipleMirrorCategories_ReturnsAll()
    {
        const string yaml = """
            config:
              https:
                port: 8080
              sync:
                schedule: []
            files:
              mirror:
                base_path: /mirror
                data:
                  cat1:
                    a.txt: https://a.com/a
                  cat2:
                    b.txt: https://b.com/b
            """;

        var cfg = Deserialize(yaml);
        Assert.Equal(2, cfg.Files.Mirror.Data.Count);
        Assert.Equal("https://a.com/a", cfg.Files.Mirror.Data["cat1"]["a.txt"]);
        Assert.Equal("https://b.com/b", cfg.Files.Mirror.Data["cat2"]["b.txt"]);
    }

    [Fact]
    public void ConfigSection_LogDefaults_AreSane()
    {
        var section = new FileSyncConfig.ConfigSection
        {
            Https = new FileSyncConfig.ConfigSection.HttpsSection(),
            Sync = new FileSyncConfig.ConfigSection.SyncSection()
        };
        Assert.Equal("logs/filesync.log", section.Log.Path);
        Assert.Null(section.Log.Rotation);
        Assert.Empty(section.Auth);
    }

    [Fact]
    public void FileSection_MirrorDefaults_AreEmpty()
    {
        var section = new FileSyncConfig.FileSection
        {
            Mirror = new FileSyncConfig.FileSection.MirrorSection()
        };
        Assert.Equal("", section.Mirror.BasePath);
        Assert.Empty(section.Mirror.Data);
    }
}
