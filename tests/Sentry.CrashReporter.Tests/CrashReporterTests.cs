namespace Sentry.CrashReporter.Tests;

using Microsoft.Extensions.DependencyInjection;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;
using Path = System.IO.Path;

public class CrashReporterTests
{
    [SetUp]
    public void SetUp()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new AppConfig());
        services.AddSingleton<ICacheService>(new MemoryCacheService());
        App.Services = services.BuildServiceProvider();
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task LoadAsync(string filePath)
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var file = await StorageFile.GetFileFromPathAsync(filePath);
        var reporter = new Services.CrashReporter(file, client.Object);

        // Act
        var envelope = await reporter.LoadAsync();

        // Assert
        Assert.That(envelope, Is.Not.Null);
        Assert.That(envelope!.FilePath, Is.EqualTo(filePath));
    }

    [Test]
    public async Task LoadAsync_Null()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var reporter = new Services.CrashReporter(null, client.Object);

        // Act
        var envelope = await reporter.LoadAsync();

        // Assert
        Assert.That(envelope, Is.Null);
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitAsync_WithValidEnvelope_CallsSentryClient(string filePath)
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var tempDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var file = await CopyFixtureAsync(filePath, tempDir);
        var reporter = new Services.CrashReporter(file, client.Object);

        try
        {
            // Act
            var envelope = await reporter.LoadAsync();
            await reporter.SubmitAsync(envelope!);

            // Assert
            Assert.That(envelope, Is.Not.Null);
            client.Verify(c => c.SubmitEnvelopeAsync(It.IsAny<string>(),
                envelope!,
                It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()),
                Times.Once);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Test]
    public async Task CacheAsync_WithCacheDir_CachesEnvelopeAndMinidump()
    {
        // Arrange
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var minidump = new byte[] { 0x01, 0x02, 0x03 };
        var envelope = CreateCrashEnvelope(cacheDir, minidump);

        try
        {
            // Act
            await reporter.CacheAsync(envelope);

            // Assert
            await AssertCachedCrashEnvelope(cacheDir, minidump);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task CacheAsync_WithCacheDirAndSourceEnvelopeWithoutMinidump_MovesEnvelope()
    {
        // Arrange
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object);
        var rootDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var sourcePath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var sourceSiblingPath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d-extra.txt");
        var cacheDir = Path.Combine(rootDir, "cache");
        var envelopePath = Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var cacheSiblingPath = Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d-extra.txt");
        var envelope = CreateCrashEnvelopeWithoutMinidump(cacheDir);
        await WriteSourceEnvelopeAsync(envelope, sourcePath);
        await File.WriteAllBytesAsync(sourceSiblingPath, [0x04]);
        var sourceBytes = await File.ReadAllBytesAsync(sourcePath);

        try
        {
            // Act
            await reporter.CacheAsync(envelope);

            // Assert
            File.Exists(sourcePath).Should().BeFalse();
            File.Exists(envelopePath).Should().BeTrue();
            (await File.ReadAllBytesAsync(envelopePath)).Should().Equal(sourceBytes);
            File.Exists(sourceSiblingPath).Should().BeFalse();
            File.Exists(cacheSiblingPath).Should().BeTrue();
            (await File.ReadAllBytesAsync(cacheSiblingPath)).Should().Equal([0x04]);
            Directory.GetFiles(cacheDir, "*.dmp").Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    [Test]
    public async Task CacheAsync_WithCacheDirAndSourceEnvelopeWithMinidump_SplitsEnvelopeAndDeletesSource()
    {
        // Arrange
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object);
        var rootDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var sourcePath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var sourceSiblingPath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d-extra.txt");
        var cacheDir = Path.Combine(rootDir, "cache");
        var envelope = CreateCrashEnvelope(cacheDir, [0x01, 0x02, 0x03]);
        await WriteSourceEnvelopeAsync(envelope, sourcePath);
        await File.WriteAllBytesAsync(sourceSiblingPath, [0x04]);

        try
        {
            // Act
            await reporter.CacheAsync(envelope);

            // Assert
            File.Exists(sourcePath).Should().BeFalse();
            File.Exists(sourceSiblingPath).Should().BeFalse();
            File.Exists(Path.Combine(cacheDir, Path.GetFileName(sourceSiblingPath))).Should().BeFalse();
            await AssertCachedCrashEnvelope(cacheDir, [0x01, 0x02, 0x03]);
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    [Test]
    public async Task CacheAsync_WithNoCaching_DoesNotCacheCrashEnvelope()
    {
        // Arrange
        var cacheKeep = new MemoryCacheService(CacheKeep.None);
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object, cacheKeep);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);

        try
        {
            // Act
            await reporter.CacheAsync(envelope);

            // Assert
            Directory.Exists(cacheDir).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task CacheAsync_WithoutCacheDir_DeletesSourceEnvelope()
    {
        // Arrange
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object);
        var rootDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var sourcePath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var sourceSiblingPath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d-extra.txt");
        var envelope = CreateCrashEnvelopeWithoutMinidump();
        await WriteSourceEnvelopeAsync(envelope, sourcePath);
        await File.WriteAllBytesAsync(sourceSiblingPath, [0x04]);

        try
        {
            // Act
            await reporter.CacheAsync(envelope);

            // Assert
            File.Exists(sourcePath).Should().BeFalse();
            File.Exists(sourceSiblingPath).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    [Test]
    public async Task CacheAsync_WithoutCacheDir_WhenSourcePathIsInvalid_DoesNotThrow()
    {
        // Arrange
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object);
        var envelope = CreateCrashEnvelopeWithoutMinidump();
        envelope.FilePath = "invalid\0path";

        // Act
        var action = () => reporter.CacheAsync(envelope);

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Test]
    public async Task CacheAsync_WhenEnvelopeWriteFails_DoesNotCreateFinalEnvelopeAndAllowsRetry()
    {
        // Arrange
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelopeWithoutMinidump(cacheDir);
        var envelopePath = Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");

        try
        {
            // Act
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            await reporter.CacheAsync(envelope, cancellation.Token);

            // Assert
            File.Exists(envelopePath).Should().BeFalse();
            Directory.GetFiles(cacheDir, "*.tmp").Should().BeEmpty();

            await reporter.CacheAsync(envelope);
            File.Exists(envelopePath).Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithCacheDir_WhenCrashEnvelopeSubmitFails_CachesCrashEnvelopeAndMinidump()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        client.Setup(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("upload failed"));

        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var minidump = new byte[] { 0x01, 0x02, 0x03 };
        var envelope = CreateCrashEnvelope(cacheDir, minidump);

        try
        {
            // Act
            var ex = await Assert.ThrowsAsync<HttpRequestException>(() => reporter.SubmitAsync(envelope));

            // Assert
            ex?.Message.Should().Be("upload failed");
            await AssertCachedCrashEnvelope(cacheDir, minidump);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithCacheDir_WhenCrashEnvelopeSubmitIsCanceled_CachesCrashEnvelopeAndMinidump()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        client.Setup(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException("upload canceled"));

        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var minidump = new byte[] { 0x01, 0x02, 0x03 };
        var envelope = CreateCrashEnvelope(cacheDir, minidump);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        try
        {
            // Act
            var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
                reporter.SubmitAsync(envelope, cancellationToken: cancellation.Token));

            // Assert
            ex?.Message.Should().Be("upload canceled");
            await AssertCachedCrashEnvelope(cacheDir, minidump);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithCacheDir_WhenCrashEnvelopeSubmitFailsRepeatedly_CachesCrashEnvelopeOnce()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        client.Setup(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("send failed"));

        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01], eventId: null);

        try
        {
            // Act
            var firstException = await Assert.ThrowsAsync<InvalidOperationException>(() => reporter.SubmitAsync(envelope));
            var secondException = await Assert.ThrowsAsync<InvalidOperationException>(() => reporter.SubmitAsync(envelope));

            // Assert
            firstException?.Message.Should().Be("send failed");
            secondException?.Message.Should().Be("send failed");
            Directory.GetFiles(cacheDir, "*.envelope").Should().HaveCount(1);
            Directory.GetFiles(cacheDir, "*.dmp").Should().HaveCount(1);
            client.Verify(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), envelope, It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()),
                Times.Exactly(2));
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithCacheDir_WhenCachedCrashEnvelopeSubmitSucceeds_DeletesMinidump()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        client.SetupSequence(c => c.SubmitEnvelopeAsync(
                It.IsAny<string>(),
                It.IsAny<Envelope>(),
                It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("upload failed"))
            .ReturnsAsync([]);

        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelopePath = Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var minidumpPath = Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.dmp");
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);

        try
        {
            // Act
            var ex = await Assert.ThrowsAsync<HttpRequestException>(() => reporter.SubmitAsync(envelope));
            await reporter.SubmitAsync(envelope);

            // Assert
            ex?.Message.Should().Be("upload failed");
            File.Exists(envelopePath).Should().BeFalse();
            File.Exists(minidumpPath).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithCacheKeepAlways_WhenCachedCrashEnvelopeSubmitSucceeds_PreservesCache()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        client.SetupSequence(c => c.SubmitEnvelopeAsync(
                It.IsAny<string>(),
                It.IsAny<Envelope>(),
                It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("upload failed"))
            .ReturnsAsync([]);

        var cacheKeep = new MemoryCacheService(CacheKeep.Always);
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object, cacheKeep);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);

        try
        {
            // Act
            var ex = await Assert.ThrowsAsync<HttpRequestException>(() => reporter.SubmitAsync(envelope));
            await reporter.SubmitAsync(envelope);

            // Assert
            ex?.Message.Should().Be("upload failed");
            await AssertCachedCrashEnvelope(cacheDir, [0x01]);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithCacheDir_WhenCrashEnvelopeSubmitSucceeds_DoesNotCacheCrashEnvelope()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);

        try
        {
            // Act
            await reporter.SubmitAsync(envelope);

            // Assert
            Directory.Exists(cacheDir).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithOfflineCache_WhenCrashEnvelopeSubmitSucceeds_DoesNotCacheCrashEnvelope()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var cacheKeep = new MemoryCacheService(CacheKeep.Offline);
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object, cacheKeep);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);

        try
        {
            // Act
            await reporter.SubmitAsync(envelope);

            // Assert
            Directory.Exists(cacheDir).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithNoCaching_WhenCrashEnvelopeSubmitSucceeds_DoesNotCacheCrashEnvelope()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var cacheKeep = new MemoryCacheService(CacheKeep.None);
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object, cacheKeep);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);

        try
        {
            // Act
            await reporter.SubmitAsync(envelope);

            // Assert
            Directory.Exists(cacheDir).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithCacheKeepAlways_WhenCrashEnvelopeSubmitSucceeds_CachesSplitEnvelope()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var cacheKeep = new MemoryCacheService(CacheKeep.Always);
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object, cacheKeep);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);

        try
        {
            // Act
            await reporter.SubmitAsync(envelope);

            // Assert
            await AssertCachedCrashEnvelope(cacheDir, [0x01]);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task CacheAsync_WithSubmittingCrashEnvelope_DoesNotCacheCrashEnvelope()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var submitCompletion = new TaskCompletionSource<UploadError[]>();
        client.Setup(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .Returns(submitCompletion.Task);

        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);
        var submitTask = reporter.SubmitAsync(envelope);

        try
        {
            // Act
            await reporter.CacheAsync(envelope);
            submitCompletion.SetResult([]);
            await submitTask;

            // Assert
            Directory.Exists(cacheDir).Should().BeFalse();
        }
        finally
        {
            if (!submitCompletion.Task.IsCompleted)
            {
                submitCompletion.SetResult([]);
                await submitTask;
            }

            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WhenCrashEnvelopeSubmitSucceeds_DeletesSourceEnvelope()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var rootDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var sourcePath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var cacheSiblingPath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d-1.dmp");
        var extraSiblingPath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d-extra.txt");
        var nonSiblingPath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.dmp");
        var envelope = CreateCrashEnvelopeWithoutMinidump();
        await WriteSourceEnvelopeAsync(envelope, sourcePath);
        await File.WriteAllBytesAsync(cacheSiblingPath, [0x01]);
        await File.WriteAllBytesAsync(extraSiblingPath, [0x02]);
        await File.WriteAllBytesAsync(nonSiblingPath, [0x03]);

        try
        {
            // Act
            await reporter.SubmitAsync(envelope);

            // Assert
            File.Exists(sourcePath).Should().BeFalse();
            File.Exists(cacheSiblingPath).Should().BeFalse();
            File.Exists(extraSiblingPath).Should().BeFalse();
            File.Exists(nonSiblingPath).Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    [Test]
    public async Task CacheAsync_WithSubmittedCrashEnvelope_DoesNotCacheCrashEnvelope()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);

        try
        {
            // Act
            await reporter.SubmitAsync(envelope);
            await reporter.CacheAsync(envelope);

            // Assert
            Directory.Exists(cacheDir).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task CacheAsync_WithSubmittedCrashEnvelope_WhenFeedbackSubmitFails_DoesNotCacheCrashEnvelope()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        client.SetupSequence(c => c.SubmitEnvelopeAsync(
                It.IsAny<string>(),
                It.IsAny<Envelope>(),
                It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([])
            .ThrowsAsync(new HttpRequestException("feedback failed"));

        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        reporter.UpdateFeedback(new Feedback("John Doe", "john.doe@example.com", "It crashed!"));
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);

        try
        {
            // Act
            var ex = await Assert.ThrowsAsync<HttpRequestException>(() => reporter.SubmitAsync(envelope));
            await reporter.CacheAsync(envelope);

            // Assert
            ex?.Message.Should().Be("feedback failed");
            Directory.Exists(cacheDir).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitAsync_WithFeedback_CallsSentryClientTwice(string filePath)
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var tempDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var file = await CopyFixtureAsync(filePath, tempDir);
        var reporter = new Services.CrashReporter(file, client.Object);
        var submittedEnvelopes = new List<Envelope>();
        client.Setup(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .Callback<string, Envelope, IProgress<TransferProgress>?, CancellationToken>((_, e, _, _) => submittedEnvelopes.Add(e));
        var feedback = new Feedback("John Doe", "john.doe@example.com", "It crashed!");

        try
        {
            // Act
            var envelope = await reporter.LoadAsync();
            reporter.UpdateFeedback(feedback);
            await reporter.SubmitAsync(envelope!);

            // Assert
            Assert.That(envelope, Is.Not.Null);
            Assert.That(submittedEnvelopes, Has.Count.EqualTo(2));
            Assert.That(submittedEnvelopes[0], Is.EqualTo(envelope));
            var feedbackEnvelope = submittedEnvelopes[1];
            Assert.That(feedbackEnvelope.Items, Has.Count.EqualTo(1));
            var feedbackItem = feedbackEnvelope.Items[0];
            Assert.That(feedbackItem.Header["type"]!.GetValue<string>(), Is.EqualTo("feedback"));
            var feedbackJson = JsonNode.Parse(feedbackItem.Payload)!.AsObject();
            var feedbackContext = feedbackJson["contexts"]!["feedback"]!;
            Assert.That(feedbackContext["name"]!.GetValue<string>(), Is.EqualTo(feedback.Name));
            Assert.That(feedbackContext["contact_email"]!.GetValue<string>(), Is.EqualTo(feedback.Email));
            Assert.That(feedbackContext["message"]!.GetValue<string>(), Is.EqualTo(feedback.Message));
            var eventId = envelope!.TryGetEventId();
            Assert.That(feedbackContext["associated_event_id"]!.GetValue<string>(), Is.EqualTo(eventId!.Replace("-", "")));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithGpuCrash_SubmitsCrashAndGpuCrashEnvelopes()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var submittedEnvelopes = new List<Envelope>();
        client.Setup(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .Callback<string, Envelope, IProgress<TransferProgress>?, CancellationToken>((_, e, _, _) => submittedEnvelopes.Add(e));
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        reporter.UpdateFeedback(new Feedback("John Doe", "john.doe@example.com", "It crashed!"));
        var envelope = CreateGpuCrashEnvelope();

        // Act
        await reporter.SubmitAsync(envelope);

        // Assert
        submittedEnvelopes.Should().HaveCount(3);
        var (crash, gpuCrash, feedback) = (submittedEnvelopes[0], submittedEnvelopes[1], submittedEnvelopes[2]);
        crash.TryGetEventId().Should().Be(envelope.TryGetEventId());
        crash.Items.Should().HaveCount(3);
        gpuCrash.TryGetEventId().Should().NotBe(envelope.TryGetEventId());
        gpuCrash.Items.Should().HaveCount(3);
        feedback.Items.Single().TryParseAsJson()!.TryGetString("contexts.feedback.associated_event_id")
            .Should().Be(envelope.TryGetEventId()!.Replace("-", ""));
        envelope.Items.Should().HaveCount(5);
    }

    [Test]
    public async Task SubmitAsync_WithGpuCrash_WhenCrashSubmitFails_CachesUnsplitCrashEnvelope()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        client.Setup(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("upload failed"));
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateGpuCrashEnvelope(cacheDir);

        try
        {
            // Act
            await Assert.ThrowsAsync<HttpRequestException>(() => reporter.SubmitAsync(envelope));

            // Assert
            client.Verify(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()),
                Times.Once);
            Directory.GetFiles(cacheDir, "*.envelope").Should().ContainSingle();
            await using var file = File.OpenRead(Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope"));
            var cachedEnvelope = await Envelope.DeserializeAsync(file);
            cachedEnvelope.Items.Select(i => i.TryGetHeader("filename"))
                .Should().Equal(new string?[] { null, "game.log", "crash.nv-gpudmp", "shader.nvdbg" });
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithGpuCrash_WhenGpuCrashSubmitFails_CachesGpuCrashEnvelopeAndRetriesOnlyIt()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var submittedEnvelopes = new List<Envelope>();
        client.Setup(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .Returns<string, Envelope, IProgress<TransferProgress>?, CancellationToken>((_, e, _, _) =>
            {
                submittedEnvelopes.Add(e);
                return submittedEnvelopes.Count == 2
                    ? Task.FromException<UploadError[]>(new HttpRequestException("upload failed"))
                    : Task.FromResult<UploadError[]>([]);
            });
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateGpuCrashEnvelope(cacheDir);

        try
        {
            // Act
            var ex = await Assert.ThrowsAsync<HttpRequestException>(() => reporter.SubmitAsync(envelope));
            var gpuCrashEventId = submittedEnvelopes[1].TryGetEventId();
            var cachedGpuCrashPath = Path.Combine(cacheDir, $"{gpuCrashEventId}.envelope");
            var cachedAfterFailure = File.Exists(cachedGpuCrashPath);
            await reporter.SubmitAsync(envelope);

            // Assert
            ex?.Message.Should().Be("upload failed");
            cachedAfterFailure.Should().BeTrue();
            submittedEnvelopes.Should().HaveCount(3);
            submittedEnvelopes[2].Should().BeSameAs(submittedEnvelopes[1]);
            File.Exists(cachedGpuCrashPath).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithGpuCrash_KeepsSourceEnvelopeUntilGpuCrashIsSubmitted()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var tempDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var sourcePath = Path.Combine(tempDir, "source.envelope");
        var sourceExists = new List<bool>();
        client.Setup(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .Callback<string, Envelope, IProgress<TransferProgress>?, CancellationToken>((_, _, _, _) => sourceExists.Add(File.Exists(sourcePath)));
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var envelope = CreateGpuCrashEnvelope();
        await WriteSourceEnvelopeAsync(envelope, sourcePath);

        try
        {
            // Act
            await reporter.SubmitAsync(envelope);

            // Assert
            sourceExists.Should().Equal(true, true);
            File.Exists(sourcePath).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithGpuCrash_NumbersTransfersAcrossBothEnvelopes()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        client.Setup(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .Callback<string, Envelope, IProgress<TransferProgress>?, CancellationToken>((_, _, p, _) =>
            {
                p?.Report(new TransferProgress(0, 1, 0, 10));
                p?.Report(new TransferProgress(0, 1, 10, 10));
            });
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        var envelope = CreateGpuCrashEnvelope();
        var progress = new ListProgress();

        // Act
        await reporter.SubmitAsync(envelope, progress);

        // Assert
        progress.Values.Should().Equal(
            new TransferProgress(0, 2, 0, 10),
            new TransferProgress(0, 2, 10, 10),
            new TransferProgress(1, 2, 0, 10),
            new TransferProgress(1, 2, 10, 10));
    }

    private sealed class ListProgress : IProgress<TransferProgress>
    {
        public List<TransferProgress> Values { get; } = [];
        public void Report(TransferProgress value) => Values.Add(value);
    }

    [Test]
    [TestCase("data/empty_headers_eof.envelope")]
    public async Task SubmitAsync_NoDsn_Throws(string filePath)
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var file = await StorageFile.GetFileFromPathAsync(filePath);
        var reporter = new Services.CrashReporter(file, client.Object);

        // Act
        var envelope = await reporter.LoadAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => reporter.SubmitAsync(envelope!));

        // Assert
        Assert.That(ex?.Message, Does.Match(@"\bDSN\b"));
    }

    [Test]
    public async Task CacheAsync_WithMinidumpAttachmentRef_MovesMinidump()
    {
        // Arrange
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object);
        var rootDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var sourcePath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var sourceMinidumpPath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.dmp");
        var cacheDir = Path.Combine(rootDir, "cache");
        var envelopePath = Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var minidumpPath = Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.dmp");
        var envelope = CreateCrashEnvelopeWithoutMinidump(cacheDir);
        envelope.AddItem(CreateMinidumpAttachmentRef(Path.GetFileName(sourceMinidumpPath)));
        await WriteSourceEnvelopeAsync(envelope, sourcePath);
        await File.WriteAllBytesAsync(sourceMinidumpPath, [0x01, 0x02, 0x03]);

        try
        {
            // Act
            await reporter.CacheAsync(envelope);

            // Assert
            File.Exists(sourcePath).Should().BeFalse();
            File.Exists(sourceMinidumpPath).Should().BeFalse();
            File.Exists(envelopePath).Should().BeTrue();
            (await File.ReadAllBytesAsync(minidumpPath)).Should().Equal([0x01, 0x02, 0x03]);
            envelope.TryGetAttachmentRefPath(envelope.Items.Single(i => i.IsAttachmentRef)).Should().Be(minidumpPath);
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    [Test]
    public async Task CacheAsync_WithAttachmentRefAndMinidump_MovesAttachmentRef()
    {
        // Arrange
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object);
        var rootDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var sourcePath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var sourceRefPath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d-large.bin");
        var cacheDir = Path.Combine(rootDir, "cache");
        var cacheRefPath = Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d-large.bin");
        var envelope = CreateCrashEnvelope(cacheDir, [0x01, 0x02, 0x03]);
        envelope.AddItem(EnvelopeItem.CreateAttachmentRef(Path.GetFileName(sourceRefPath), 1));
        await WriteSourceEnvelopeAsync(envelope, sourcePath);
        await File.WriteAllBytesAsync(sourceRefPath, [0x04]);

        try
        {
            // Act
            await reporter.CacheAsync(envelope);

            // Assert
            File.Exists(sourcePath).Should().BeFalse();
            File.Exists(sourceRefPath).Should().BeFalse();
            (await File.ReadAllBytesAsync(cacheRefPath)).Should().Equal([0x04]);
            (await File.ReadAllBytesAsync(Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.dmp")))
                .Should().Equal([0x01, 0x02, 0x03]);
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithCacheKeepAlways_MovesAttachmentRef()
    {
        // Arrange
        var cacheKeep = new MemoryCacheService(CacheKeep.Always);
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object, cacheKeep);
        var rootDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var sourcePath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var sourceMinidumpPath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.dmp");
        var cacheDir = Path.Combine(rootDir, "cache");
        var envelope = CreateCrashEnvelopeWithoutMinidump(cacheDir);
        envelope.AddItem(CreateMinidumpAttachmentRef(Path.GetFileName(sourceMinidumpPath)));
        await WriteSourceEnvelopeAsync(envelope, sourcePath);
        await File.WriteAllBytesAsync(sourceMinidumpPath, [0x01, 0x02, 0x03]);

        try
        {
            // Act
            await reporter.SubmitAsync(envelope);

            // Assert
            File.Exists(sourcePath).Should().BeFalse();
            File.Exists(sourceMinidumpPath).Should().BeFalse();
            File.Exists(Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope")).Should().BeTrue();
            (await File.ReadAllBytesAsync(Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.dmp")))
                .Should().Equal([0x01, 0x02, 0x03]);
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WhenCrashEnvelopeSubmitSucceeds_DeletesAttachmentRefOnly()
    {
        // Arrange
        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, new Mock<ISentryClient>().Object);
        var rootDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var sourcePath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var sourceMinidumpPath = Path.Combine(rootDir, "external", "c993afb6-b4ac-48a6-b61b-2558e601d65d.dmp");
        var pickedPath = Path.Combine(rootDir, "picked.iso");
        var envelope = CreateCrashEnvelopeWithoutMinidump();
        envelope.AddItem(CreateMinidumpAttachmentRef(Path.GetFileName(sourceMinidumpPath)));
        envelope.AddItem(EnvelopeItem.CreateAttachmentRef(pickedPath, 1));
        await WriteSourceEnvelopeAsync(envelope, sourcePath);
        await File.WriteAllBytesAsync(sourceMinidumpPath, [0x01]);
        await File.WriteAllBytesAsync(pickedPath, [0x02]);

        try
        {
            // Act
            await reporter.SubmitAsync(envelope);

            // Assert
            File.Exists(sourcePath).Should().BeFalse();
            File.Exists(sourceMinidumpPath).Should().BeFalse();
            File.Exists(pickedPath).Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WithNativeAttachmentRef_UploadsAttachment()
    {
        // Arrange
        using var server = WireMockServer.Start();
        server.Given(Request.Create().UsingPost().WithPath("/api/42/upload/"))
            .RespondWith(Response.Create()
                .WithStatusCode(HttpStatusCode.Created)
                .WithHeader("Location", "/api/42/upload/abc/"));
        server.Given(Request.Create().UsingMethod("PATCH").WithPath("/api/42/upload/abc/"))
            .RespondWith(Response.Create()
                .WithStatusCode(HttpStatusCode.NoContent)
                .WithHeader("Upload-Offset", "10")
                .WithHeader("Location", "/api/42/upload/abc/?signature=final"));
        server.Given(Request.Create().UsingPost().WithPath("/api/42/envelope/"))
            .RespondWith(Response.Create().WithStatusCode(HttpStatusCode.OK));

        var services = new ServiceCollection();
        services.AddHttpClient(nameof(SentryClient)).AddStandardResilienceHandler(App.ConfigureResilience);
        var client = new SentryClient(services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>());

        // the native fixture with an attachment-ref as native writes it for an external crash reporter
        var rootDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelopePath = Path.Combine(rootDir, "external", "f25f4aa3-f5d5-4bc4-39ef-6f7458a116bc.envelope");
        var attachmentPath = Path.Combine(rootDir, "external", "f25f4aa3-f5d5-4bc4-39ef-6f7458a116bc-sentry-large-attachment");
        var dsn = new UriBuilder(server.Url!) { UserName = "e12d836b15bb49d7bbf99e64295d995b", Path = "/42" }.Uri;
        var native = await File.ReadAllBytesAsync("data/native.envelope");
        var refPayload = $"{{\"path\":\"{Path.GetFileName(attachmentPath)}\"}}";
        Directory.CreateDirectory(Path.GetDirectoryName(envelopePath)!);
        await using (var stream = File.Create(envelopePath))
        {
            await stream.WriteAsync(Encoding.UTF8.GetBytes(
                $"{{\"dsn\":\"{dsn}\",\"event_id\":\"f25f4aa3-f5d5-4bc4-39ef-6f7458a116bc\"}}\n"));
            await stream.WriteAsync(native.AsMemory(Array.IndexOf(native, (byte)'\n') + 1));
            await stream.WriteAsync(Encoding.UTF8.GetBytes(
                $"{{\"type\":\"attachment\",\"content_type\":\"application/vnd.sentry.attachment-ref+json\",\"filename\":\".sentry-large-attachment\",\"attachment_type\":\"event.attachment\",\"attachment_length\":10,\"length\":{refPayload.Length}}}\n{refPayload}"));
        }
        var data = Enumerable.Range(0, 10).Select(i => (byte)i).ToArray();
        await File.WriteAllBytesAsync(attachmentPath, data);
        var reporter = new Services.CrashReporter(await StorageFile.GetFileFromPathAsync(envelopePath), client);

        try
        {
            // Act
            var envelope = await reporter.LoadAsync();
            await reporter.SubmitAsync(envelope!);

            // Assert
            var create = server.LogEntries.Single(e => e.RequestMessage!.Path == "/api/42/upload/").RequestMessage!;
            create.Headers!["Upload-Length"].Should().Equal("10");
            var patch = server.LogEntries.Single(e => e.RequestMessage!.Method == "PATCH").RequestMessage!;
            patch.BodyAsBytes.Should().Equal(data);
            var submit = server.LogEntries.Single(e => e.RequestMessage!.Path == "/api/42/envelope/").RequestMessage!;
            var submitted = await Envelope.DeserializeAsync(new MemoryStream(submit.BodyAsBytes!));
            submitted.TryGetEventId().Should().Be("f25f4aa3-f5d5-4bc4-39ef-6f7458a116bc");
            submitted.Items.Should().Contain(i => i.TryGetType() == "event");
            var placeholder = submitted.Items.Single(i => i.IsAttachmentRef);
            placeholder.TryGetHeader("filename").Should().Be(".sentry-large-attachment");
            placeholder.TryParseAsJson()!.ToJsonString().Should().Be("{\"location\":\"/api/42/upload/abc/?signature=final\"}");
            File.Exists(envelopePath).Should().BeFalse();
            File.Exists(attachmentPath).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, true);
            }
        }
    }

    [Test]
    public async Task SubmitAsync_WhenAttachmentUploadFails_SubmitsReportAndReturnsError()
    {
        // Arrange
        var client = new Mock<ISentryClient>();
        var uploadError = new UploadError(EnvelopeItem.CreateAttachment("large.bin", [0x01]), new HttpRequestException("upload declined"));
        client.SetupSequence(c => c.SubmitEnvelopeAsync(
                It.IsAny<string>(),
                It.IsAny<Envelope>(),
                It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([uploadError])
            .ReturnsAsync([]);

        var reporter = new Services.CrashReporter(new Mock<IStorageFile>().Object, client.Object);
        reporter.UpdateFeedback(new Feedback("John Doe", "john.doe@example.com", "It crashed!"));
        var cacheDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateCrashEnvelope(cacheDir, [0x01]);

        try
        {
            // Act
            var errors = await reporter.SubmitAsync(envelope);

            // Assert
            errors.Should().Equal(uploadError);
            client.Verify(c => c.SubmitEnvelopeAsync(It.IsAny<string>(), It.IsAny<Envelope>(), It.IsAny<IProgress<TransferProgress>>(), It.IsAny<CancellationToken>()),
                Times.Exactly(2));
            Directory.Exists(cacheDir).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                Directory.Delete(cacheDir, true);
            }
        }
    }

    private static Envelope CreateCrashEnvelope(
        string? cacheDir,
        byte[] minidump,
        string? eventId = "c993afb6b4ac48a6b61b2558e601d65d")
    {
        var header = new JsonObject
        {
            ["dsn"] = "https://e12d836b15bb49d7bbf99e64295d995b:@sentry.io/42"
        };
        if (cacheDir is not null)
        {
            header["cache_dir"] = cacheDir;
        }
        if (eventId is not null)
        {
            header["event_id"] = eventId;
        }

        return new Envelope(
            header,
            [
                new EnvelopeItem(
                    new JsonObject { ["type"] = "event" },
                    Encoding.UTF8.GetBytes(new JsonObject { ["message"] = "crashed" }.ToJsonString())),
                new EnvelopeItem(
                    new JsonObject
                    {
                        ["type"] = "attachment",
                        ["length"] = minidump.Length,
                        ["attachment_type"] = "event.minidump",
                        ["filename"] = "minidump.dmp"
                    },
                    minidump)
            ]);
    }

    private static Envelope CreateGpuCrashEnvelope(string? cacheDir = null)
    {
        var envelope = CreateCrashEnvelope(cacheDir, [0x01, 0x02]);
        envelope.AddItem(EnvelopeItem.CreateAttachment("game.log", [0x03]));
        envelope.AddItem(EnvelopeItem.CreateAttachment("crash.nv-gpudmp", [0x04, 0x05, 0x06]));
        envelope.AddItem(EnvelopeItem.CreateAttachment("shader.nvdbg", [0x07]));
        return envelope;
    }

    private static Envelope CreateCrashEnvelopeWithoutMinidump(string? cacheDir = null)
    {
        var header = new JsonObject
        {
            ["dsn"] = "https://e12d836b15bb49d7bbf99e64295d995b:@sentry.io/42",
            ["event_id"] = "c993afb6b4ac48a6b61b2558e601d65d"
        };
        if (cacheDir is not null)
        {
            header["cache_dir"] = cacheDir;
        }

        return new Envelope(
            header,
            [
                new EnvelopeItem(
                    new JsonObject { ["type"] = "event" },
                    Encoding.UTF8.GetBytes(new JsonObject { ["message"] = "crashed" }.ToJsonString()))
            ]);
    }

    private static EnvelopeItem CreateMinidumpAttachmentRef(string path)
    {
        var item = EnvelopeItem.CreateAttachmentRef(path, 3);
        item.Header["attachment_type"] = "event.minidump";
        return item;
    }

    private static async Task WriteSourceEnvelopeAsync(Envelope envelope, string sourcePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
        await using var stream = File.Create(sourcePath);
        await envelope.SerializeAsync(stream);
        envelope.FilePath = sourcePath;
    }

    private static async Task<StorageFile> CopyFixtureAsync(string filePath, string tempDir)
    {
        Directory.CreateDirectory(tempDir);
        var tempPath = Path.Combine(tempDir, Path.GetFileName(filePath));
        File.Copy(filePath, tempPath);
        return await StorageFile.GetFileFromPathAsync(tempPath);
    }

    private static async Task AssertCachedCrashEnvelope(string cacheDir, byte[] minidump)
    {
        var envelopePath = Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");
        var minidumpPath = Path.Combine(cacheDir, "c993afb6-b4ac-48a6-b61b-2558e601d65d.dmp");
        File.Exists(envelopePath).Should().BeTrue();
        File.Exists(minidumpPath).Should().BeTrue();
        (await File.ReadAllBytesAsync(minidumpPath)).Should().Equal(minidump);

        await using var file = File.OpenRead(envelopePath);
        var cachedEnvelope = await Envelope.DeserializeAsync(file);
        cachedEnvelope.TryGetEventId().Should().Be("c993afb6-b4ac-48a6-b61b-2558e601d65d");
        cachedEnvelope.Items.Should().HaveCount(1);
        cachedEnvelope.Items.Should().NotContain(i => i.TryGetHeader("attachment_type") == "event.minidump");
        cachedEnvelope.Items.Single().TryGetType().Should().Be("event");
    }
}
