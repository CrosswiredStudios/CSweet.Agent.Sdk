namespace CSweet.Agent.SDK;

// Paths belong to the input being repaired. Never expose indexes into generated parent rows.
internal sealed record RefinementField(string Collection, int Position, string Name, object? Options)
{
    internal sealed record Target(int Index, string Title, string Description);
    internal static AgentModelJsonException Invalid(string collection, int position, string name, string reason,
        object? options = null) => new($"{collection}[{position}].{name}: {reason}")
        { Field = new(collection, position, name, options) };

    internal static void CheckText(string collection, int i, string? title, string? description,
        IReadOnlyList<string>? criteria)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw Invalid(collection, i, "title", "Empty title. Name the specific outcome.");
        if (string.IsNullOrWhiteSpace(description))
            throw Invalid(collection, i, "description", "Empty description. Describe the work and its boundaries.");
        if (criteria is not { Count: > 0 } || criteria.Any(string.IsNullOrWhiteSpace))
            throw Invalid(collection, i, "acceptanceCriteria", "Supply a nonempty list of observable checks.");
    }

    internal static void Role(string collection, int i, string? role, WorkRefinementRequest request)
    {
        if (!request.Roles.Any(r => r.RoleKey == role))
            throw Invalid(collection, i, "roleKey", $"Unavailable role '{role}'. Select an offered role qualified for the work.",
                request.Roles.Select(r => r.RoleKey));
    }

    internal static void ValidateItems(IReadOnlyList<WorkRefinementItem> items, WorkRefinementRequest request)
    {
        Dependencies("items", "prerequisiteIndexes", items.Select(i => i.PrerequisiteIndexes).ToArray(), items);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var kind = request.Kinds.SingleOrDefault(k => k.Kind == item.Kind)
                ?? throw Invalid("items", i, "kind", $"Unknown kind '{item.Kind}'. Choose a supplied work kind.", request.Kinds.Select(k => k.Kind));
            CheckText("items", i, item.Title, item.Description, item.AcceptanceCriteria);
            if (kind.ParentKind == null && item.ParentIndex != null)
                throw Invalid("items", i, "parentIndex", "Root work requires null.");
            if (kind.ParentKind != null && (item.ParentIndex is not int p || p < 0 || p >= i || items[p].Kind != kind.ParentKind))
                throw Invalid("items", i, "parentIndex", $"Select an earlier {kind.ParentKind} parent.",
                    Enumerable.Range(0,i).Where(n => items[n].Kind == kind.ParentKind));
            if (kind.Executable) Role("items", i, item.RoleKey, request);
            else if (item.RoleKey != null) throw Invalid("items", i, "roleKey", "Container work requires null.");
        }
    }

    internal static void Dependencies(string collection, string field, IReadOnlyList<int>?[] graph,
        IReadOnlyList<WorkRefinementItem>? items = null)
    {
        for (var i = 0; i < graph.Length; i++)
        {
            bool Eligible(int n) => items == null || items[n].RoleKey != null;
            AgentModelJsonException Error(string problem) => Invalid(collection, i, field,
                $"{problem} List earlier executable prerequisites from the offered options. Use [] if none are required.",
                Enumerable.Range(0, i).Where(Eligible).Select(n => new { index=n, title=items?[n].Title }));
            if (graph[i] is not { } edges) throw Error("Missing list.");
            foreach (var n in edges)
            {
                if (n == i) throw Error($"Self-dependency on {n}.");
                if (n < 0 || n >= graph.Length) throw Error($"Unknown reference {n}.");
                if (n < i)
                {
                    if (!Eligible(n)) throw Error($"Container {n} cannot supply an execution result.");
                    continue;
                }
                // A forward edge is always invalid. Distinguish a cycle in the combined graph.
                var seen = new HashSet<int>();
                var todo = new Stack<int>();
                todo.Push(n);
                while (todo.TryPop(out var next))
                {
                    if (next == i) throw Error($"Dependency cycle through {n} back to {i}.");
                    if (next < 0 || next >= graph.Length || !seen.Add(next)) continue;
                    foreach (var edge in graph[next] ?? []) todo.Push(edge);
                }
                throw Error($"Forward reference {n}.");
            }
        }
    }
}
