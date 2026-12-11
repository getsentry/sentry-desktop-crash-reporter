namespace Sentry.CrashReporter.Tests;

using Path = System.IO.Path;

public class EnvelopeTests
{
    [Test]
    public async Task ParseTwoItems()
    {
        await using var file = File.OpenRead("data/two_items.envelope");
        var envelope = await Envelope.FromFileStreamAsync(file);

        envelope.TryGetDsn().Should().Be("https://e12d836b15bb49d7bbf99e64295d995b:@sentry.io/42");
        envelope.TryGetEventId().Should().Be("9ec79c33ec9942ab8353589fcb2e04dc");
        envelope.Items.Should().HaveCount(2);

        var attachment = envelope.Items[0];
        attachment.TryGetType().Should().Be("attachment");
        attachment.TryGetHeader("content_type").Should().Be("text/plain");
        attachment.TryGetHeader("filename").Should().Be("hello.txt");
        attachment.Payload.Length.Should().Be(10);
        attachment.TryParseAsJson()?.Should().BeNull();

        var message = envelope.Items[1];
        message.TryGetType().Should().Be("event");
        message.TryGetHeader("content_type").Should().Be("application/json");
        message.TryGetHeader("filename").Should().Be("application.log");
        message.Payload.Length.Should().Be(41);
        message.TryParseAsJson()?.ToJsonString().Should().Be("""{"message":"hello world","level":"error"}""");
    }

    [Test]
    public async Task ParseTwoEmptyAttachments()
    {
        await using var file = File.OpenRead("data/two_empty_attachments.envelope");
        var envelope = await Envelope.DeserializeAsync(file);

        envelope.TryGetDsn().Should().BeNull();
        envelope.TryGetEventId().Should().Be("9ec79c33ec9942ab8353589fcb2e04dc");
        envelope.Items.Should().HaveCount(2);

        foreach (var attachment in envelope.Items)
        {
            attachment.TryGetType().Should().Be("attachment");
            attachment.TryGetHeader("content_type").Should().BeNull();
            attachment.TryGetHeader("filename").Should().BeNull();
            attachment.Payload.Length.Should().Be(0);
            attachment.TryParseAsJson()?.Should().BeNull();
        }
    }

    [Test]
    public async Task ParseImplicitLength()
    {
        await using var file = File.OpenRead("data/implicit_length.envelope");
        var envelope = await Envelope.DeserializeAsync(file);

        envelope.TryGetDsn().Should().BeNull();
        envelope.TryGetEventId().Should().Be("9ec79c33ec9942ab8353589fcb2e04dc");
        envelope.Items.Should().HaveCount(1);

        var attachment = envelope.Items[0];
        attachment.TryGetType().Should().Be("attachment");
        attachment.TryGetHeader("content_type").Should().BeNull();
        attachment.TryGetHeader("filename").Should().BeNull();
        attachment.Payload.Length.Should().Be(10);
        attachment.TryParseAsJson()?.Should().BeNull();
    }

    [Test]
    public async Task ParseEmptyHeadersEof()
    {
        await using var file = File.OpenRead("data/empty_headers_eof.envelope");
        var envelope = await Envelope.DeserializeAsync(file);

        envelope.TryGetDsn().Should().BeNull();
        envelope.TryGetEventId().Should().BeNull();
        envelope.Items.Should().HaveCount(1);

        var session = envelope.Items[0];
        session.TryGetType().Should().Be("session");
        session.Payload.Length.Should().Be(75);
        session.TryParseAsJson()?.ToJsonString().Should()
            .Be("""{"started":"2020-02-07T14:16:00Z","attrs":{"release":"sentry-test@1.0.0"}}""");
    }

    [Test]
    public async Task ParseBinaryAttachment()
    {
        await using var file = File.OpenRead("data/binary_attachment.envelope");
        var envelope = await Envelope.DeserializeAsync(file);

        envelope.TryGetDsn().Should().BeNull();
        envelope.TryGetEventId().Should().Be("9ec79c33ec9942ab8353589fcb2e04dc");
        envelope.Items.Should().HaveCount(1);

        var binary = envelope.Items[0];
        binary.TryGetType().Should().Be("attachment");
        binary.Payload.Length.Should().Be(3);
        binary.Payload.Should().BeEquivalentTo([0xFF, 0xFE, 0xFD]);
    }

    [Test]
    public async Task ParseBreakpad_TryGetMinidump_ReturnsMinidump()
    {
        // Arrange
        await using var file = File.OpenRead("data/breakpad.envelope");
        var envelope = await Envelope.DeserializeAsync(file);

        // Act
        var minidump = envelope.TryGetMinidump();

        // Assert
        minidump.Should().NotBeNull();
        minidump!.Streams.Should().NotBeEmpty();
        minidump.Streams.Select(s => s.Data).OfType<Minidump.ExceptionStream>().Should().HaveCount(1);
    }

    [Test]
    public async Task ParseInproc_TryGetMinidump_ReturnsNull()
    {
        // Arrange
        await using var file = File.OpenRead("data/inproc.envelope");
        var envelope = await Envelope.DeserializeAsync(file);

        // Act
        var minidump = envelope.TryGetMinidump();

        // Assert
        minidump.Should().BeNull();
    }

    [Test]
    public async Task ParseEmpty_TryGetException_ReturnsNull()
    {
        // Arrange
        await using var file = File.OpenRead("data/empty_headers_eof.envelope");
        var envelope = await Envelope.DeserializeAsync(file);

        // Act
        var exception = envelope.TryGetException();

        // Assert
        exception.Should().BeNull();
    }

    [Test]
    public async Task ParseInproc_TryGetException_ReturnsException()
    {
        // Arrange
        await using var file = File.OpenRead("data/inproc.envelope");
        var envelope = await Envelope.DeserializeAsync(file);

        // Act
        var exception = envelope.TryGetException();

        // Assert
        exception.Should().NotBeNull();
        exception!.Type.Should().Be("SIGSEGV");
        exception.Value.Should().Be("Segfault");
    }

    [Test]
    public async Task ParseBreakpad_TryGetException_ReturnsException()
    {
        // Arrange
        await using var file = File.OpenRead("data/breakpad.envelope");
        var envelope = await Envelope.DeserializeAsync(file);

        // Act
        var exception = envelope.TryGetException();

        // Assert
        exception.Should().NotBeNull();
        exception!.Type.Should().Be("EXCEPTION_ACCESS_VIOLATION");
        exception.Value.Should().BeNull();
    }

    [Test]
    public void Format_WithJsonPayload_IsPrettyPrinted()
    {
        // Arrange
        var envelope = Envelope.FromJson(
            new JsonObject { ["event_id"] = "dc6e5422-dd17-4467-921c-cf11121a373c" },
            [
                (
                    new JsonObject { ["type"] = "event" },
                    new JsonObject { ["message"] = "test" }
                )
            ]);

        // Act
        var formatted = envelope.Format();

        // Assert
        formatted.Header.Should().Be("""
                                     {
                                       "event_id": "dc6e5422-dd17-4467-921c-cf11121a373c"
                                     }
                                     """);
        formatted.Items.Single().Payload.Should().Be("""
                                                     {
                                                       "message": "test"
                                                     }
                                                     """);
    }

    [Test]
    public void Format_WithBinaryPayload_IsHexFormatted()
    {
        // Arrange
        var header = new JsonObject { ["event_id"] = "dc6e5422-dd17-4467-921c-cf11121a373c" };
        var itemHeader = new JsonObject { ["type"] = "attachment" };
        var payload = Enumerable.Range(0, 100).Select(i => (byte)i).ToArray();
        var envelope = new Envelope(header, [new EnvelopeItem(itemHeader, payload)]);

        // Act
        var formatted = envelope.Format();

        // Assert
        formatted.Header.Should().Be("""
                                     {
                                       "event_id": "dc6e5422-dd17-4467-921c-cf11121a373c"
                                     }
                                     """);
        formatted.Items.Single().Payload.Should().Be("00 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F 10 11 12 13 14 15 16 17 18 19 1A 1B 1C 1D 1E 1F...");
    }

    [Test]
    public void CreateAttachment_BuildsExpectedHeader()
    {
        var item = EnvelopeItem.CreateAttachment("log.txt", Encoding.UTF8.GetBytes("hello"));

        item.TryGetType().Should().Be("attachment");
        item.TryGetHeader("filename").Should().Be("log.txt");
        item.Header["length"]!.GetValue<int>().Should().Be(5);
        item.Header.ContainsKey("content_type").Should().BeFalse();
        item.Payload.Should().BeEquivalentTo(Encoding.UTF8.GetBytes("hello"));
    }

    [Test]
    public void ItemsChanged_FiresOnAddAndRemove()
    {
        var envelope = new Envelope(new JsonObject(), Array.Empty<EnvelopeItem>());
        var fired = 0;
        envelope.ItemsChanged += (_, _) => fired++;

        var item = EnvelopeItem.CreateAttachment("a.bin", [0x01]);
        envelope.AddItem(item);
        envelope.RemoveItem(item);

        fired.Should().Be(2);
    }

    [Test]
    public async Task MutateItems_RoundTripsThroughSerialization()
    {
        await using var file = File.OpenRead("data/two_items.envelope");
        var envelope = await Envelope.FromFileStreamAsync(file);
        envelope.Items.Should().HaveCount(2);

        var original = envelope.Items[0];
        envelope.RemoveItem(original);
        envelope.AddItem(EnvelopeItem.CreateAttachment("added.bin", [0x0A, 0x0B, 0x0C]));

        using var stream = new MemoryStream();
        await envelope.SerializeAsync(stream);
        stream.Seek(0, SeekOrigin.Begin);
        var reparsed = await Envelope.DeserializeAsync(stream);

        reparsed.Items.Should().HaveCount(2);
        reparsed.Items.Should().NotContain(i => i.TryGetHeader("filename") == original.TryGetHeader("filename"));
        var added = reparsed.Items.Last();
        added.TryGetType().Should().Be("attachment");
        added.TryGetHeader("filename").Should().Be("added.bin");
        added.Payload.Should().BeEquivalentTo(new byte[] { 0x0A, 0x0B, 0x0C });
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    [TestCase("data/two_empty_attachments.envelope")]
    [TestCase("data/implicit_length.envelope")]
    [TestCase("data/empty_headers_eof.envelope")]
    [TestCase("data/binary_attachment.envelope")]
    [TestCase("data/breakpad.envelope")]
    [TestCase("data/inproc.envelope")]
    public async Task Serialize(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.DeserializeAsync(file);

        using var stream = new MemoryStream();
        await envelope.SerializeAsync(stream);
        await stream.FlushAsync();
        stream.Seek(0, SeekOrigin.Begin);

        const byte newLine = (byte)'\n';
        var bytes = await stream.ReadBytesAsync(CancellationToken.None);
        bytes.Should().StartWith(Encoding.UTF8.GetBytes(envelope.Header.ToJsonString()).Append(newLine));
        bytes.Should().EndWith(
            envelope.Items
                .SelectMany(i =>
                    Encoding.UTF8.GetBytes(i.Header.ToJsonString())
                        .Append(newLine)
                        .Concat(i.Payload)
                        .Append(newLine)
                )
                .ToArray()
        );
    }

    [Test]
    [TestCase("event.nv_gpudmp", "event.nv_shader_debug")]
    [TestCase("event.attachment", "event.attachment")]
    public void TrySplitGpuCrash_WithGpuDumps_MovesThemToSeparateEnvelope(string gpuDumpType, string shaderDebugType)
    {
        var envelope = CreateGpuCrashEnvelope(gpuDumpType, shaderDebugType);

        var split = envelope.TrySplitGpuCrash();

        split.Should().NotBeNull();
        var (crash, gpuCrash) = split!;

        envelope.Items.Should().HaveCount(5);
        crash.Header.Should().BeSameAs(envelope.Header);
        crash.Items.Select(i => i.TryGetHeader("filename")).Should().Equal(new string?[] { null, "minidump.dmp", "game.log" });

        gpuCrash.TryGetDsn().Should().Be(envelope.TryGetDsn());
        gpuCrash.Header["trace"]!["trace_id"]!.GetValue<string>().Should().Be("4c79f60c11214eb38604f4ae0781bfb2");
        gpuCrash.TryGetEventId().Should().NotBeNullOrEmpty().And.NotBe(envelope.TryGetEventId());
        gpuCrash.Items.Select(i => i.TryGetType()).Should().Equal("event", "attachment", "attachment");
        gpuCrash.Items.Skip(1).Select(i => i.TryGetHeader("attachment_type"))
            .Should().Equal("event.nv_gpudmp", "event.nv_shader_debug");

        var payload = gpuCrash.TryGetEvent()!.TryParseAsJson()!;
        payload.TryGetString("event_id").Should().Be(gpuCrash.TryGetEventId());
        payload.TryGetString("tags.CrashType").Should().Be("GPUCrash");
        payload.ContainsKey("exception").Should().BeFalse();
        payload.ContainsKey("threads").Should().BeFalse();
        payload.ContainsKey("debug_meta").Should().BeFalse();

        envelope.TryGetEvent()!.TryParseAsJson()!.ContainsKey("exception").Should().BeTrue();
        envelope.Items[3].TryGetHeader("attachment_type").Should().Be(gpuDumpType);
    }

    [Test]
    public void TrySplitGpuCrash_WithoutGpuDump_ReturnsNull()
    {
        var envelope = CreateGpuCrashEnvelope("event.nv_gpudmp", "event.nv_shader_debug");
        envelope.RemoveItem(envelope.Items[3]);

        envelope.TrySplitGpuCrash().Should().BeNull();
    }

    [Test]
    public void TrySplitGpuCrash_WithSameCrash_DerivesSameGpuCrashEventId()
    {
        var envelope = CreateGpuCrashEnvelope("event.nv_gpudmp", "event.nv_shader_debug");
        var first = envelope.TrySplitGpuCrash()!.GpuCrash.TryGetEventId();

        envelope.Header["event_id"] = "c993afb6b4ac48a6b61b2558e601d65d";
        var second = envelope.TrySplitGpuCrash()!.GpuCrash.TryGetEventId();

        second.Should().Be(first);
    }

    [Test]
    public void TrySplitGpuCrash_WithGpuCrashEnvelope_ReturnsNull()
    {
        var envelope = CreateGpuCrashEnvelope("event.nv_gpudmp", "event.nv_shader_debug");

        envelope.TrySplitGpuCrash()!.GpuCrash.TrySplitGpuCrash().Should().BeNull();
    }

    [Test]
    public void SetPayload_UpdatesLength()
    {
        var item = EnvelopeItem.CreateAttachment("log.txt", Encoding.UTF8.GetBytes("hello"));
        var envelope = new Envelope(new JsonObject(), [item]);

        envelope.SetPayload(item, Encoding.UTF8.GetBytes("hello world"));

        item.Header["length"]!.GetValue<int>().Should().Be(11);
        item.Payload.Should().BeEquivalentTo(Encoding.UTF8.GetBytes("hello world"));
    }

    [Test]
    public void SetPayload_WithoutLength_AddsNoLength()
    {
        var item = new EnvelopeItem(new JsonObject { ["type"] = "event" }, Encoding.UTF8.GetBytes("{}"));
        var envelope = new Envelope(new JsonObject(), [item]);

        envelope.SetPayload(item, Encoding.UTF8.GetBytes("""{"level":"fatal"}"""));

        item.Header.ContainsKey("length").Should().BeFalse();
        item.Payload.Should().BeEquivalentTo(Encoding.UTF8.GetBytes("""{"level":"fatal"}"""));
    }

    [Test]
    public void SetPayload_FiresItemsChanged()
    {
        var item = new EnvelopeItem(new JsonObject { ["type"] = "event" }, Encoding.UTF8.GetBytes("{}"));
        var envelope = new Envelope(new JsonObject(), [item]);
        var fired = 0;
        envelope.ItemsChanged += (_, _) => fired++;

        envelope.SetPayload(item, Encoding.UTF8.GetBytes("""{"level":"fatal"}"""));

        fired.Should().Be(1);
    }

    [Test]
    public void CreateAttachmentRef_BuildsExpectedHeader()
    {
        var path = Path.Combine(Path.GetTempPath(), "large.iso");
        var item = EnvelopeItem.CreateAttachmentRef(path, 4_600_000_000);

        item.TryGetType().Should().Be("attachment");
        item.TryGetHeader("filename").Should().Be("large.iso");
        item.TryGetHeader("content_type").Should().Be("application/vnd.sentry.attachment-ref+json");
        item.Header["length"]!.GetValue<int>().Should().Be(item.Payload.Length);
        item.IsAttachmentRef.Should().BeTrue();
        item.Size.Should().Be(4_600_000_000);
        item.TryGetAttachmentRefPath().Should().Be(path);
    }

    [Test]
    public void TryGetAttachmentRefPath_WithBareFilename_ResolvesNextToEnvelope()
    {
        var directory = Path.Combine(Path.GetTempPath(), "external");
        var envelope = new Envelope(new JsonObject(), [EnvelopeItem.CreateAttachmentRef("large.bin", 1)])
        {
            FilePath = Path.Combine(directory, "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope")
        };

        envelope.TryGetAttachmentRefPath(envelope.Items[0]).Should().Be(Path.Combine(directory, "large.bin"));
    }

    [Test]
    public void TryGetAttachmentRefPath_WithAbsolutePath_ReturnsPath()
    {
        var path = Path.Combine(Path.GetTempPath(), "large.bin");
        var envelope = new Envelope(new JsonObject(), [EnvelopeItem.CreateAttachmentRef(path, 1)]);

        envelope.TryGetAttachmentRefPath(envelope.Items[0]).Should().Be(path);
    }

    [Test]
    public async Task TryGetAttachmentRefPath_WithAbsolutePathFromFile_ReturnsNull()
    {
        var path = Path.Combine(Path.GetTempPath(), "large.bin");
        var source = new Envelope(new JsonObject(), [EnvelopeItem.CreateAttachmentRef(path, 1)]);
        using var stream = new MemoryStream();
        await source.SerializeAsync(stream);
        stream.Position = 0;

        var envelope = await Envelope.DeserializeAsync(stream);

        envelope.TryGetAttachmentRefPath(envelope.Items[0]).Should().BeNull();
    }

    [Test]
    [TestCase("../large.bin")]
    [TestCase("sub/large.bin")]
    public void TryGetAttachmentRefPath_WithRelativePath_ReturnsNull(string path)
    {
        var envelope = new Envelope(new JsonObject(), [EnvelopeItem.CreateAttachmentRef(path, 1)])
        {
            FilePath = Path.Combine(Path.GetTempPath(), "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope")
        };

        envelope.TryGetAttachmentRefPath(envelope.Items[0]).Should().BeNull();
    }

    [Test]
    public void TrySplitGpuCrash_WithAttachmentRef_ResolvesNextToSourceEnvelope()
    {
        var directory = Path.Combine(Path.GetTempPath(), "external");
        var envelope = CreateGpuCrashEnvelope("event.nv_gpudmp", "event.nv_shader_debug");
        envelope.AddItem(EnvelopeItem.CreateAttachmentRef("large.nv-gpudmp", 1));
        envelope.FilePath = Path.Combine(directory, "c993afb6-b4ac-48a6-b61b-2558e601d65d.envelope");

        var gpuCrash = envelope.TrySplitGpuCrash()!.GpuCrash;
        var item = gpuCrash.Items.Single(i => i.IsAttachmentRef);

        gpuCrash.TryGetAttachmentRefPath(item).Should().Be(Path.Combine(directory, "large.nv-gpudmp"));
    }

    [Test]
    public void TryGetAttachments_WithAttachmentRef_ReturnsSizeAndPath()
    {
        var path = Path.Combine(Path.GetTempPath(), "large.iso");
        var envelope = new Envelope(new JsonObject(), [EnvelopeItem.CreateAttachmentRef(path, 4_600_000_000)]);

        var attachment = envelope.TryGetAttachments().Single();

        attachment.Filename.Should().Be("large.iso");
        attachment.Size.Should().Be(4_600_000_000);
        attachment.Path.Should().Be(path);
    }

    private static Envelope CreateGpuCrashEnvelope(string gpuDumpType, string shaderDebugType)
    {
        var header = new JsonObject
        {
            ["dsn"] = "https://e12d836b15bb49d7bbf99e64295d995b:@sentry.io/42",
            ["event_id"] = "c993afb6-b4ac-48a6-b61b-2558e601d65d",
            ["trace"] = new JsonObject { ["trace_id"] = "4c79f60c11214eb38604f4ae0781bfb2" }
        };
        var payload = new JsonObject
        {
            ["event_id"] = "c993afb6-b4ac-48a6-b61b-2558e601d65d",
            ["level"] = "fatal",
            ["tags"] = new JsonObject { ["CrashType"] = "GPUCrash" },
            ["exception"] = new JsonObject { ["values"] = new JsonArray() },
            ["threads"] = new JsonObject { ["values"] = new JsonArray() },
            ["debug_meta"] = new JsonObject { ["images"] = new JsonArray() }
        };

        return new Envelope(header,
        [
            new EnvelopeItem(new JsonObject { ["type"] = "event" }, Encoding.UTF8.GetBytes(payload.ToJsonString())),
            CreateAttachment("minidump.dmp", "event.minidump", [0x01, 0x02]),
            EnvelopeItem.CreateAttachment("game.log", [0x03]),
            CreateAttachment("crash.nv-gpudmp", gpuDumpType, [0x04, 0x05, 0x06]),
            CreateAttachment("shader.nvdbg", shaderDebugType, [0x07])
        ]);
    }

    private static EnvelopeItem CreateAttachment(string filename, string attachmentType, byte[] data)
    {
        var item = EnvelopeItem.CreateAttachment(filename, data);
        item.Header["attachment_type"] = attachmentType;
        return item;
    }
}
