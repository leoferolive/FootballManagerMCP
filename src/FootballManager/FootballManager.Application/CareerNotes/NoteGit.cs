using System.Diagnostics;

namespace FootballManager.Application.CareerNotes;

/// <summary>Runs the git CLI, with a timeout. Never throws: a failure comes back as an exit code of -1 and its text.</summary>
internal static class NoteGit
{
    public sealed record Outcome(int ExitCode, string Output)
    {
        public bool Ok => ExitCode == 0;
    }

    public static async Task<Outcome> RunAsync(string workingDirectory, IEnumerable<string> arguments, TimeSpan timeout, CancellationToken cancellationToken, string? sshCommand = null)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        // A pulled commit is input from the remote: a symlink in it (mode 120000) would otherwise be checked out as a real
        // link and could point a note's path outside the notes folder. With this, git writes it as a plain file holding the
        // target's name. Set for every command, so a clone's own config can't turn it back on.
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add("core.symlinks=false");

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        // Never wait for a password or a prompt: a push that needs one fails instead of hanging.
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        // Nor for a Git Credential Manager window (the API has no one to answer it; the timeout would be the only way out).
        info.Environment["GCM_INTERACTIVE"] = "never";

        if (!string.IsNullOrWhiteSpace(sshCommand))
        {
            // For a deploy key: which key and known_hosts ssh uses. Set in the environment, never in the arguments or the output.
            info.Environment["GIT_SSH_COMMAND"] = sshCommand;
        }

        Process process;

        try
        {
            process = Process.Start(info) ?? throw new InvalidOperationException("git didn't start.");
        }
        catch (Exception exception)
        {
            return new Outcome(-1, $"git couldn't be run: {exception.Message}");
        }

        using (process)
        {
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timer.CancelAfter(timeout);

            try
            {
                await process.WaitForExitAsync(timer.Token);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                    // Already gone.
                }

                return new Outcome(-1, cancellationToken.IsCancellationRequested ? "git was cancelled." : $"git didn't finish in {timeout.TotalSeconds:0} seconds and was stopped.");
            }

            var text = (await output).Trim();
            var errors = (await error).Trim();
            return new Outcome(process.ExitCode, string.Join(Environment.NewLine, new[] { text, errors }.Where(s => s.Length > 0)));
        }
    }
}
