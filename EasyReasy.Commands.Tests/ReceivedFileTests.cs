using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Tests
{
    /// <summary>
    /// A file an HTTP answer carries: saved to disk (<see cref="SavedFile"/>) or answered (<see cref="AnsweredFile"/>).
    /// </summary>
    [TestClass]
    public class ReceivedFileTests
    {
        private static readonly byte[] Content = { 1, 2, 3 };

        private readonly string _directory = Directory.CreateTempSubdirectory().FullName;

        [TestCleanup]
        public void DeleteDirectory()
        {
            Directory.Delete(_directory, recursive: true);
        }

        [TestMethod]
        public async Task SaveAsync_ToADirectory_SavesUnderTheServersName()
        {
            using HttpResponseMessage response = Answer(Content, "scan å.pdf");

            SavedFile saved = await SavedFile.SaveAsync(response, new LocalPath(_directory), "fallback", CancellationToken.None);

            Assert.AreEqual(Path.Combine(_directory, "scan å.pdf"), saved.Path);
            CollectionAssert.AreEqual(Content, File.ReadAllBytes(saved.Path));
            CollectionAssert.AreEqual(new[] { saved.Path }, Directory.GetFiles(_directory));
            using JsonDocument result = JsonDocument.Parse(saved.ToResult(new JsonObject { ["fileId"] = "f" }).Json);
            Assert.AreEqual("f", result.RootElement.GetProperty("fileId").GetString());
            Assert.AreEqual(saved.Path, result.RootElement.GetProperty("path").GetString());
            Assert.AreEqual(3, result.RootElement.GetProperty("bytes").GetInt64());
            Assert.AreEqual("application/pdf", result.RootElement.GetProperty("contentType").GetString());
        }

        [TestMethod]
        [DataRow("../../escape.pdf", "escape.pdf")]
        [DataRow("/etc/escape.pdf", "escape.pdf")]
        [DataRow("..\\..\\escape.pdf", "escape.pdf")]
        [DataRow("C:\\escape.pdf", "escape.pdf")]
        [DataRow("..", "fallback")]
        [DataRow(".", "fallback")]
        [DataRow("a/..", "fallback")]
        [DataRow("dir/", "fallback")]
        [DataRow("a\0b.pdf", "a_b.pdf")]
        [DataRow(null, "fallback")]
        public async Task SaveAsync_NameThatIsAPathOrNone_StaysInTheDirectory(string? serverName, string expected)
        {
            using MemoryStream content = new MemoryStream(Content);

            SavedFile saved = await SavedFile.SaveAsync(content, null, new LocalPath(_directory), serverName, "fallback", CancellationToken.None);

            Assert.AreEqual(Path.Combine(_directory, expected), saved.Path);
            Assert.IsTrue(File.Exists(saved.Path));
        }

        [TestMethod]
        public async Task SaveAsync_FallbackThatIsAPath_StaysInTheDirectory()
        {
            using MemoryStream content = new MemoryStream(Content);

            SavedFile saved = await SavedFile.SaveAsync(content, null, new LocalPath(_directory), null, "../escape.pdf", CancellationToken.None);

            Assert.AreEqual(Path.Combine(_directory, "escape.pdf"), saved.Path);
        }

        [TestMethod]
        public async Task SaveAsync_NeitherNameNamesAFile_IsAMistakeInTheApplication()
        {
            using MemoryStream content = new MemoryStream(Content);

            await Assert.ThrowsExceptionAsync<ArgumentException>(
                () => SavedFile.SaveAsync(content, null, new LocalPath(_directory), "..", "a/..", CancellationToken.None));
        }

        [TestMethod]
        public async Task SaveAsync_NameInTheAnswerThatIsAPath_StaysInTheDirectory()
        {
            using HttpResponseMessage response = Answer(Content, "../escape.pdf");

            SavedFile saved = await SavedFile.SaveAsync(response, new LocalPath(_directory), "fallback", CancellationToken.None);

            Assert.AreEqual(Path.Combine(_directory, "escape.pdf"), saved.Path);
        }

        [TestMethod]
        public async Task SaveAsync_FileThatExists_IsRefusedAndKept()
        {
            string path = Path.Combine(_directory, "kept.txt");
            File.WriteAllText(path, "kept");
            using HttpResponseMessage response = Answer(Content, "x");

            CommandException exception = await Assert.ThrowsExceptionAsync<CommandException>(
                () => SavedFile.SaveAsync(response, new LocalPath(path), "fallback", CancellationToken.None));

            Assert.AreEqual($"{path} already exists; the CLI does not overwrite files.", exception.Message);
            Assert.AreEqual("kept", File.ReadAllText(path));
        }

        [TestMethod]
        public async Task SaveAsync_AnotherSaveUnderway_IsRefusedAndItsPartialFileKept()
        {
            string path = Path.Combine(_directory, "file.bin");
            File.WriteAllText(path + ".partial", "another's");
            using HttpResponseMessage response = Answer(Content, "x");

            CommandException exception = await Assert.ThrowsExceptionAsync<CommandException>(
                () => SavedFile.SaveAsync(response, new LocalPath(path), "fallback", CancellationToken.None));

            StringAssert.StartsWith(exception.Message, $"{path}.partial already exists");
            Assert.AreEqual("another's", File.ReadAllText(path + ".partial"));
        }

        [TestMethod]
        public async Task SaveAsync_DownloadThatBreaksOff_LeavesNothing()
        {
            using InterruptedStream content = new InterruptedStream(() => throw new IOException("The connection was reset."));

            await Assert.ThrowsExceptionAsync<IOException>(
                () => SavedFile.SaveAsync(content, null, new LocalPath(_directory), "a", "a", CancellationToken.None));

            Assert.AreEqual(0, Directory.GetFileSystemEntries(_directory).Length);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task SaveAsync_CancelledMidway_StopsAndLeavesNothing(bool fromAnAnswer)
        {
            using CancellationTokenSource caller = new CancellationTokenSource();
            using InterruptedStream content = new InterruptedStream(caller.Cancel);
            using HttpResponseMessage response = new HttpResponseMessage { Content = new StreamContent(content) };
            LocalPath output = new LocalPath(_directory);

            OperationCanceledException exception = await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => fromAnAnswer
                ? SavedFile.SaveAsync(response, output, "a", caller.Token)
                : SavedFile.SaveAsync(content, null, output, "a", "a", caller.Token));

            Assert.AreEqual(caller.Token, exception.CancellationToken);
            Assert.AreEqual(0, Directory.GetFileSystemEntries(_directory).Length);
        }

        [TestMethod]
        public async Task SaveAsync_TargetMadeWhileSaving_IsRefusedAndKept()
        {
            string path = Path.Combine(_directory, "file.bin");
            using InterruptedStream content = new InterruptedStream(() => File.WriteAllText(path, "another's"));

            CommandException exception = await Assert.ThrowsExceptionAsync<CommandException>(
                () => SavedFile.SaveAsync(content, null, new LocalPath(path), null, "a", CancellationToken.None));

            Assert.AreEqual($"{path} already exists; the CLI does not overwrite files.", exception.Message);
            Assert.AreEqual("another's", File.ReadAllText(path));
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(_directory));
        }

        [TestMethod]
        public async Task SaveAsync_PartialFileThatCannotBeRemoved_StillSaysWhyTheSaveFailed()
        {
            if (OperatingSystem.IsWindows())
            {
                Assert.Inconclusive("An open file cannot be replaced by a directory on Windows.");
            }

            string partial = Path.Combine(_directory, "a.partial");
            using InterruptedStream content = new InterruptedStream(() =>
            {
                // A directory is not a file File.Delete removes.
                File.Delete(partial);
                Directory.CreateDirectory(partial);
                throw new IOException("The connection was reset.");
            });

            IOException exception = await Assert.ThrowsExceptionAsync<IOException>(
                () => SavedFile.SaveAsync(content, null, new LocalPath(_directory), "a", "a", CancellationToken.None));

            Assert.AreEqual("The connection was reset.", exception.Message);
        }

        [TestMethod]
        public async Task SaveAsync_DirectoryThatIsNotThere_IsRefusedNamingTheFile()
        {
            string path = Path.Combine(_directory, "none", "file.bin");
            using HttpResponseMessage response = Answer(Content, "x");

            CommandException exception = await Assert.ThrowsExceptionAsync<CommandException>(
                () => SavedFile.SaveAsync(response, new LocalPath(path), "fallback", CancellationToken.None));

            StringAssert.StartsWith(exception.Message, $"{path} could not be written: ");
        }

        [TestMethod]
        public async Task AnswerAsync_FileUnderTheCap_IsBesideItsJson()
        {
            using HttpResponseMessage response = Answer(Content, "../scan.pdf");

            CommandResult result = await AnsweredFile.AnswerAsync(response, "fallback", new JsonObject { ["fileId"] = "f" }, "Too large.", CancellationToken.None);

            Assert.AreEqual("""{"fileId":"f","name":"scan.pdf","contentType":"application/pdf","bytes":3}""", result.Json);
            Assert.AreEqual("scan.pdf", result.File?.Name);
            CollectionAssert.AreEqual(Content, result.File?.Content);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task AnswerAsync_FileOfExactlyTheCap_IsAnswered(bool declaresItsLength)
        {
            using HttpResponseMessage response = Answer(AnsweredFile.MaxBytes, declaresItsLength ? AnsweredFile.MaxBytes : null, out _);

            CommandResult result = await AnsweredFile.AnswerAsync(response, "fallback", new JsonObject(), "Too large.", CancellationToken.None);

            Assert.AreEqual(AnsweredFile.MaxBytes, result.File?.Content.LongLength);
        }

        [TestMethod]
        [DataRow(AnsweredFile.MaxBytes + 1, DisplayName = "declared")]
        [DataRow(null, DisplayName = "undeclared")]
        [DataRow(3L, DisplayName = "understated")]
        public async Task AnswerAsync_FileOneByteOverTheCap_IsRefusedWhateverLengthIsDeclared(long? declaredLength)
        {
            using HttpResponseMessage response = Answer(AnsweredFile.MaxBytes + 1, declaredLength, out _);

            CommandException exception = await Assert.ThrowsExceptionAsync<CommandException>(
                () => AnsweredFile.AnswerAsync(response, "fallback", new JsonObject(), "Too large.", CancellationToken.None));

            Assert.AreEqual("Too large.", exception.Message);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task AnswerAsync_FileFarOverTheCap_IsNotReadToTheEnd(bool declaresItsLength)
        {
            const long Size = AnsweredFile.MaxBytes * 3;
            using HttpResponseMessage response = Answer(Size, declaresItsLength ? Size : null, out ZeroStream content);

            await Assert.ThrowsExceptionAsync<CommandException>(
                () => AnsweredFile.AnswerAsync(response, "fallback", new JsonObject(), "Too large.", CancellationToken.None));

            Assert.IsTrue(content.Position <= (declaresItsLength ? 0 : AnsweredFile.MaxBytes + 100_000), $"{content.Position} bytes were read.");
        }

        private static HttpResponseMessage Answer(long size, long? declaredLength, out ZeroStream content)
        {
            content = new ZeroStream(size);
            HttpResponseMessage response = new HttpResponseMessage { Content = new StreamContent(content) };
            response.Content.Headers.ContentLength = declaredLength;
            return response;
        }

        private static HttpResponseMessage Answer(byte[] content, string name)
        {
            HttpResponseMessage response = new HttpResponseMessage { Content = new ByteArrayContent(content) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = name };
            return response;
        }

        /// <summary>
        /// So many zeros, read forwards only and without saying how many.
        /// </summary>
        private class ZeroStream : Stream
        {
            private readonly long _size;
            private long _position;

            public ZeroStream(long size)
            {
                _size = size;
            }

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position { get => _position; set => throw new NotSupportedException(); }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int read = (int)Math.Min(count, _size - _position);
                Array.Clear(buffer, offset, read);
                _position += read;
                return read;
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                throw new NotSupportedException();
            }

            public override void SetLength(long value)
            {
                throw new NotSupportedException();
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                throw new NotSupportedException();
            }
        }

        /// <summary>
        /// Content more than one read long, with something happening after the first.
        /// </summary>
        private sealed class InterruptedStream : ZeroStream
        {
            private readonly Action _interrupt;
            private bool _interrupted;

            public InterruptedStream(Action interrupt)
                : base(size: 1_000_000)
            {
                _interrupt = interrupt;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (Position > 0 && !_interrupted)
                {
                    _interrupted = true;
                    _interrupt();
                }

                return base.Read(buffer, offset, count);
            }
        }
    }
}
