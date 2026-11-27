using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Factory;

internal sealed record ProjectProfile(int SchemaVersion, string Repository, string BaseCommit,
    string ValidationProfile, string[] ResourceClasses, string BaseBranch = "main",
    string GatewayModel = "auto", string PlanningMode = "manual", ExecutionSettings? Execution = null, IdeSettings? Ide = null,
    ValidationSettings? Validation = null, string[]? ProjectContext = null, string[]? CodingStandards = null, string[]? McpCapabilities = null);
internal sealed record Plan(int SchemaVersion, string PlanId, string Repository, string BaseCommit, string Objective, PlanItem[] Items);
internal sealed record PlanItem(string Key, string Title, string[] Scope, string[] AcceptanceCriteria, string[] Dependencies,
    string ValidationProfile, string[] ResourceClasses, string Risk);
internal sealed record PlanCheck(string PlanId, string Repository, string BaseCommit, string Sha256, string[] ExecutionOrder);

internal sealed class PlanException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

internal static partial class Plans
{
    private static readonly JsonSerializerOptions StrictJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 24
    };

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{0,63}$")]
    private static partial Regex Identifier();
    [GeneratedRegex(@"^[A-Za-z0-9-]{1,39}/[A-Za-z0-9_.-]{1,100}$")]
    private static partial Regex Repository();
    [GeneratedRegex(@"^(?:[a-f0-9]{40}|[a-f0-9]{64})$")]
    private static partial Regex GitSha();

    public static bool Approved(string digest, string? expectedRunId = null)
    {
        if (Env.Get("FACTORY_DAGU_PLAN_SHA256") is { } reviewed)
            return reviewed == digest && Env.Get("DAG_RUN_ID") is { } runId &&
                (expectedRunId is null || runId == expectedRunId) && Env.Notes(Env.Get("FACTORY_PLAN_REVIEW_NOTE")).Length > 0;

        return string.Equals(digest, Env.Get("APPROVED_PLAN_SHA256"), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(digest, Env.Get("VALIDATED_PLAN_SHA256"), StringComparison.OrdinalIgnoreCase);
    }

    public static PlanCheck Check(string planPath, string profilePath)
    {
        var (profile, _) = Read<ProjectProfile>(profilePath, 16 * 1024);
        var (plan, bytes) = Read<Plan>(planPath, 128 * 1024);
        if (profile.SchemaVersion != 1 || !Matches(Repository(), profile.Repository) || !Matches(GitSha(), profile.BaseCommit) ||
            !Matches(Identifier(), profile.ValidationProfile) || !ValidIds(profile.ResourceClasses, 16))
            throw new PlanException("invalid_profile", "Use a trusted project profile with a verified base commit and approved validation and resource classes.");
        if (plan.SchemaVersion != 1 || !Matches(Identifier(), plan.PlanId) || !HasText(plan.Objective, 4000) ||
            plan.Items is not { Length: >= 1 and <= 32 })
            throw new PlanException("invalid_plan", "Supply a schema-version 1 plan with a valid ID, objective, and 1–32 work items.");
        if (!string.Equals(plan.Repository, profile.Repository, StringComparison.OrdinalIgnoreCase) || plan.BaseCommit != profile.BaseCommit)
            throw new PlanException("project_mismatch", "The plan must target the trusted repository and exact approved base commit.");

        var items = new Dictionary<string, PlanItem>(StringComparer.Ordinal);
        var resources = profile.ResourceClasses.ToHashSet(StringComparer.Ordinal);
        foreach (var item in plan.Items)
        {
            if (item is null || !Matches(Identifier(), item.Key) || !items.TryAdd(item.Key, item) || !HasText(item.Title, 256) ||
                !ValidTexts(item.Scope) || !ValidTexts(item.AcceptanceCriteria) || !ValidIds(item.Dependencies, 31) ||
                !ValidIds(item.ResourceClasses, 16) || item.Risk is not ("low" or "medium" or "high"))
                throw new PlanException("invalid_item", "Each item needs a unique key, title, scope, acceptance criteria, valid dependencies and a risk.");
            if (item.ValidationProfile != profile.ValidationProfile || item.ResourceClasses.Any(resource => !resources.Contains(resource)))
                throw new PlanException("policy_mismatch", "An item requests a validation profile or resource outside the trusted project policy.");
        }

        if (items.Values.SelectMany(item => item.Dependencies).Any(key => !items.ContainsKey(key)))
            throw new PlanException("unknown_dependency", "Every dependency must refer to another item in the approved plan.");
        var order = new List<string>();
        var completed = new HashSet<string>(StringComparer.Ordinal);
        while (completed.Count < items.Count)
        {
            var ready = items.Values.Where(item => !completed.Contains(item.Key) && item.Dependencies.All(completed.Contains))
                .Select(item => item.Key).ToArray();
            if (ready.Length == 0) throw new PlanException("dependency_cycle", "Resolve the circular dependencies before submitting the plan.");
            completed.UnionWith(ready);
            order.AddRange(ready);
        }
        return new(plan.PlanId, profile.Repository, plan.BaseCommit, Convert.ToHexStringLower(SHA256.HashData(bytes)), [.. order]);
    }

    internal static (T Value, byte[] Bytes) Read<T>(string path, int limit) where T : class
    {
        using var file = File.OpenRead(path);
        if (file.Length < 1 || file.Length > limit) throw new PlanException("artifact_size", "The plan or policy artifact exceeds its size limit.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        if (file.ReadByte() != -1) throw new PlanException("artifact_changed", "The artifact changed during verification. Retry with a stable file.");
        try
        {
            var value = JsonSerializer.Deserialize<T>(bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? bytes.AsSpan(3) : bytes, StrictJson);
            return (value ?? throw new JsonException(), bytes);
        }
        catch (JsonException) { throw new PlanException("invalid_artifact", "Check the plan and policy JSON, required fields, and versioned contract."); }
    }

    private static bool Matches(Regex expression, string? text) => text is not null && expression.IsMatch(text);
    private static bool HasText(string? text, int limit) => text is not null && text.Length <= limit && !string.IsNullOrWhiteSpace(text);
    private static bool ValidTexts(string[]? items) => items is { Length: >= 1 and <= 16 } && items.All(text => HasText(text, 1000));
    private static bool ValidIds(string[]? items, int max) => items is not null && items.Length <= max &&
        items.All(text => Matches(Identifier(), text)) && items.Distinct(StringComparer.Ordinal).Count() == items.Length;
}
