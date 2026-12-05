
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Factory;

internal sealed record IssueSnapshot(int Number, string Title, string Body, string Url, string State);
internal sealed record Handoff(string Id, int Attempt, string Workspace, string Branch, string PromptPath);
internal sealed record WorkerOutcome(string HandoffId, string Result, string? Candidate, string Notes);
internal sealed record GateEvidence(string Id, int ExitCode, bool Passed, bool Truncated, long DurationMs, string Log, string Sha256, bool Skipped = false);
internal sealed record Review(string EvidenceDigest, string Notes, bool CloseIssueOnMerge = false, bool ManualAcceptanceConfirmed = false);
internal sealed record PullRequest(int Number, string Url);
internal sealed record Transition(string Stage, DateTimeOffset At);
internal sealed record WorkflowState(string Id, string DaguRunId, string Stage, IssueSnapshot Issue, ProjectProfile Profile,
    string RepositoryPath, string Gateway, string PlanDigest, int PlanRevision, string PlanSourceDigest, bool PlanApproved = false,
    Handoff? Handoff = null, WorkerOutcome[]? Outcomes = null, GateEvidence[]? Gates = null, string? EvidenceDigest = null,
    Review? Review = null, string? PublicationDigest = null, PullRequest? PullRequest = null, Transition[]? History = null, string? DaguStatus = null,
    TicketManifest? Ticket = null)
{
    public WorkerOutcome? Outcome => Outcomes?.LastOrDefault(item => item.HandoffId == Handoff?.Id);

    public WorkflowState Move(string stage) => this with
    {
        Stage = stage, History = [.. History ?? [], new(stage, DateTimeOffset.UtcNow)]
    };
}

internal sealed class WorkflowStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 32, WriteIndented = true, RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false
    };
    public string Root { get; }
    private string Runs => Path.Combine(Root, "runs");

    public WorkflowStore(bool fixture)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Root = Path.GetFullPath(fixture ? Env.Require("FACTORY_TEST_STATE_ROOT") : Path.Combine(local, "software-factory", "state"));
        Directory.CreateDirectory(Runs);
    }

    public async Task<FileStream> Lock(CancellationToken cancellation, bool goals = false)
    {
        for (var attempt = 0; ; ++attempt)
        {
            try { return new(Path.Combine(Root, goals ? "goals.lock" : "mutation.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (attempt < 30) { await Task.Delay(100, cancellation); }
            catch (IOException) { throw new PlanException("factory_busy", "Another Factory operation is in progress. Retry when it finishes."); }
        }
    }

    public WorkflowState? Find(string id)
    {
        var file = RunPath(id, "state.json");
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<WorkflowState>(stream, Json)
                ?? throw new PlanException("state_invalid", "Reconcile the invalid workflow state.");
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    public WorkflowState Read(string id) => Find(id)
        ?? throw new PlanException("run_not_found", "Select a Factory run that has a validated plan.");

    public IEnumerable<WorkflowState> List() => Directory.EnumerateDirectories(Runs)
        .Select(Path.GetFileName).OfType<string>().Where(Env.IsRunId).Select(Find).OfType<WorkflowState>();

    public void Save(WorkflowState state) => Write(RunPath(state.Id, "state.json"), JsonSerializer.SerializeToUtf8Bytes(state, Json));

    public string RunPath(string id, string basename)
    {
        if (!Env.IsRunId(id)) throw new PlanException("invalid_run_id", "Use a Factory or Dagu run ID of at most 64 ASCII letters, digits, dashes or underscores.");
        return Path.Combine(Runs, id, basename);
    }

    public string WorktreePath(string id) => Path.Combine(Root, "worktrees", id);

    public static string Digest(ReadOnlySpan<byte> body) => Convert.ToHexStringLower(SHA256.HashData(body));
    public static string Digest(string body) => Digest(Encoding.UTF8.GetBytes(body));
    public static void WriteText(string path, string body) => Write(path, Encoding.UTF8.GetBytes(body));

    public static void Write(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(content);
                file.Flush(flushToDisk: true);
            }
            for (var attempt = 0; ; ++attempt)
            {
                try
                {
                    File.Move(temp, path, overwrite: true);
                    break;
                }
                catch (Exception ex) when (attempt < 20 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(25); }
            }
        }
        finally
        {
            File.Delete(temp);
        }
    }
}

internal static class Env
{
    public static string? Get(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
    public static string Require(string name) => Get(name) ?? throw new PlanException("missing_setting", $"Set {name} before continuing.");
    public static bool IsRunId(string id) => id.Length is >= 1 and <= 64 && char.IsAsciiLetterOrDigit(id[0]) &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    public static bool IsSha(string? value) => value is { Length: 40 or 64 } &&
        value.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');
    public static bool IsDigest(string? value) => value is { Length: 64 } && IsSha(value);
    public static string RunId(string? value = null) => (value ?? Get("DAG_RUN_ID") ?? Require("FACTORY_RUN_ID")).ToLowerInvariant();

    public static string Notes(string? value, int max = 2000)
    {
        if (value is null) return "";
        if (value.Length > max || value.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
            throw new PlanException("invalid_notes", "Supply bounded plain-text notes.");
        return value.Trim();
    }

    public static void Output(string key, string value)
    {
        if (Get("DAGU_OUTPUT_FILE") is { } file)
        {
            if (value.IndexOfAny(['\r', '\n']) >= 0) throw new PlanException("invalid_output", "Dagu output values must be one line.");
            File.AppendAllText(file, $"{key}={value}\n");
        }
    }
}
