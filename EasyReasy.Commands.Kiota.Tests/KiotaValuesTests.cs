using System.Text;
using Microsoft.Kiota.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Kiota.Tests
{
    /// <summary>
    /// What a command hands a generated client besides bodies, and what it hands back unread.
    /// </summary>
    [TestClass]
    public class KiotaValuesTests
    {
        [TestMethod]
        public void KiotaArgumentTypes_Values_AreTheClientsTypes()
        {
            Assert.IsTrue(KiotaArgumentTypes.Date.TryConvert("2026-09-30", out Date date));
            Assert.AreEqual(new Date(2026, 9, 30), date);
            Assert.IsTrue(KiotaArgumentTypes.Number.TryConvert("1043.37", out double number));
            Assert.AreEqual(1043.37, number);
            Assert.IsFalse(KiotaArgumentTypes.Number.TryConvert("1e3", out _));
        }

        [TestMethod]
        public async Task ToMultipartAsync_LocalFile_IsOnePartUnderItsOwnName()
        {
            string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pdf");
            await File.WriteAllTextAsync(path, "content");
            try
            {
                PositionalDefinition<LocalPath> argument = Positional.LocalPath("path");
                LocalFile? file = null;
                CommandLineHost<string> host = new CommandLineHost<string>(
                    new CommandCatalog<string>(new[]
                    {
                        new CommandDefinition<string>
                        {
                            Command = "upload",
                            Summary = "Upload a file.",
                            Offer = CommandOffer.CommandLineOnly,
                            Effect = CommandEffect.Changes,
                            Positionals = new PositionalDefinition[] { argument },
                            Create = (arguments, _) =>
                            {
                                file = LocalFile.Existing(arguments.Get(argument));
                                return new NoCommand();
                            },
                        },
                    }),
                    new CommandLineOptions { Executable = "app", About = "Uploads." });
                host.CreateCommand(new[] { "upload", path }, () => "context");

                MultipartBody body = await (file ?? throw new InvalidOperationException("No file was read.")).ToMultipartAsync("file", CancellationToken.None);

                Assert.AreEqual("content", Encoding.UTF8.GetString(body.GetPartValue<byte[]>("file", Path.GetFileName(path)) ?? Array.Empty<byte>()));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public async Task DiscardAsync_StreamAnswered_IsDisposedOf()
        {
            MemoryStream answer = new MemoryStream();

            await ApiAnswer.DiscardAsync(Task.FromResult<Stream?>(answer));

            Assert.IsFalse(answer.CanRead);
        }

        [TestMethod]
        public async Task DiscardAsync_NoStreamAnswered_Completes()
        {
            await ApiAnswer.DiscardAsync(Task.FromResult<Stream?>(null));
        }

        [TestMethod]
        public async Task DiscardAsync_CallWithoutAnAnswer_IsAwaited()
        {
            TaskCompletionSource call = new TaskCompletionSource();

            Task discarded = ApiAnswer.DiscardAsync(call.Task);
            Assert.IsFalse(discarded.IsCompleted);
            call.SetResult();

            await discarded;
        }

        private sealed class NoCommand : ICommand
        {
            public Task<CommandResult> ExecuteAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(new CommandResult("{}"));
            }
        }
    }
}
