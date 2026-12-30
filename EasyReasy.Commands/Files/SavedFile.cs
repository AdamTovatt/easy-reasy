using System.Text.Json.Nodes;

namespace EasyReasy.Commands
{
    /// <summary>
    /// A file a command saved on the machine it runs on. Never over an existing file, and never left half-written under the name
    /// a caller will look for.
    /// </summary>
    /// <param name="Path">Where it was saved, in full.</param>
    /// <param name="Bytes">Its size.</param>
    /// <param name="ContentType">What it is, if the server said.</param>
    public sealed record SavedFile(string Path, long Bytes, string? ContentType)
    {
        /// <summary>
        /// Saves the body of <paramref name="response"/>, read as it arrives.
        /// </summary>
        /// <param name="response">The successful answer carrying the file.</param>
        /// <param name="output">A file path, or an existing directory to save it in under the name the server gives it.</param>
        /// <param name="fallbackName">The name to save it under in a directory when the server's names no file; reduced to a bare file name too.</param>
        /// <param name="cancellationToken">Cancels the download, leaving nothing behind.</param>
        /// <returns>What was saved.</returns>
        /// <exception cref="CommandException">If the file exists already, or cannot be made.</exception>
        /// <exception cref="ArgumentException">If neither name names a file.</exception>
        public static async Task<SavedFile> SaveAsync(
            HttpResponseMessage response, LocalPath output, string fallbackName, CancellationToken cancellationToken)
        {
            ReceivedFileInfo info = ReceivedFileInfo.From(response, fallbackName);

            return await WriteAsync(TargetFor(output, info.Name), info.ContentType, file => response.Content.CopyToAsync(file, cancellationToken));
        }

        /// <summary>
        /// Saves <paramref name="content"/>, such as a document that came inside a JSON answer.
        /// </summary>
        /// <param name="content">The file's bytes, read to the end.</param>
        /// <param name="contentType">What it is, if known.</param>
        /// <param name="output">A file path, or an existing directory to save it in as <paramref name="name"/>.</param>
        /// <param name="name">The name to save it under in a directory; reduced to a bare file name, so it may be a server's.</param>
        /// <param name="fallbackName">The name when <paramref name="name"/> names no file; reduced to a bare file name too.</param>
        /// <param name="cancellationToken">Cancels the save, leaving nothing behind.</param>
        /// <returns>What was saved.</returns>
        /// <exception cref="CommandException">If the file exists already, or cannot be made.</exception>
        /// <exception cref="ArgumentException">If neither name names a file.</exception>
        public static Task<SavedFile> SaveAsync(
            Stream content, string? contentType, LocalPath output, string? name, string fallbackName, CancellationToken cancellationToken)
        {
            return WriteAsync(
                TargetFor(output, ReceivedFileInfo.BareName(name, fallbackName)), contentType, file => content.CopyToAsync(file, cancellationToken));
        }

        /// <summary>
        /// Answers what was saved: <paramref name="identifying"/> with the file's <c>path</c>, <c>bytes</c> and
        /// <c>contentType</c> added.
        /// </summary>
        /// <param name="identifying">The fields saying what the file is, such as its id.</param>
        /// <returns>The result.</returns>
        public CommandResult ToResult(JsonObject identifying)
        {
            identifying["path"] = Path;
            identifying["bytes"] = Bytes;
            identifying["contentType"] = ContentType;
            return CommandResult.FromNode(identifying);
        }

        private static string TargetFor(LocalPath output, string nameInDirectory)
        {
            string path = output.FullPath;
            return Directory.Exists(path) ? System.IO.Path.Combine(path, nameInDirectory) : path;
        }

        private static async Task<SavedFile> WriteAsync(string target, string? contentType, Func<FileStream, Task> write)
        {
            if (File.Exists(target))
            {
                throw AlreadyExists(target);
            }

            // Written beside the target and moved into place once complete, so an interrupted save never leaves a truncated file
            // under the name a caller will look for.
            string partial = target + ".partial";
            FileStream file = CreatePartial(partial, target);
            long bytes;

            // Only from here is the partial file this save's own, and so its to remove on failure.
            try
            {
                await using (file)
                {
                    await write(file);
                    bytes = file.Length;
                }

                MoveIntoPlace(partial, target);
            }
            catch
            {
                TryDelete(partial);
                throw;
            }

            return new SavedFile(target, bytes, contentType);
        }

        private static void MoveIntoPlace(string partial, string target)
        {
            try
            {
                File.Move(partial, target, overwrite: false);
            }
            catch (IOException exception) when (File.Exists(target))
            {
                // Someone else's, made while this one was being saved.
                throw AlreadyExists(target, exception);
            }
        }

        /// <summary>
        /// Removes what a failed save wrote, if it can: what the caller needs to hear is why the save failed.
        /// </summary>
        private static void TryDelete(string partial)
        {
            try
            {
                File.Delete(partial);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }

        private static CommandException AlreadyExists(string target, Exception? cause = null)
        {
            string message = $"{target} already exists; the CLI does not overwrite files.";

            return cause == null ? new CommandException(message) : new CommandException(message, cause);
        }

        /// <summary>
        /// Creates the partial file, refusing one that is already there: another save to the same target is writing it, or an
        /// interrupted one left it, and either way it is not this one's to replace or remove.
        /// </summary>
        private static FileStream CreatePartial(string partial, string target)
        {
            try
            {
                return new FileStream(partial, FileMode.CreateNew, FileAccess.Write);
            }
            catch (IOException exception) when (File.Exists(partial))
            {
                throw new CommandException(
                    $"{partial} already exists: another download to {target} is running, or one was interrupted. "
                    + "Remove it once nothing is writing to it, then try again.",
                    exception);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new CommandException($"{target} could not be written: {exception.Message}", exception);
            }
        }
    }
}
