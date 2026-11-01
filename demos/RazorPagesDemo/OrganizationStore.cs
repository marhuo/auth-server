using System.Text.Json;

namespace RazorPagesDemo;

// The demo's own data about an organization: whether it has paid. The name is in the auth server.
public record Organization(Guid Id, bool Paid, DateTimeOffset? PaidAt);

// Stores the organizations in a JSON file instead of a database.
public class OrganizationStore(string path)
{
    private readonly Lock _lock = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public Organization? Get(Guid id)
    {
        lock (_lock)
            return Load().GetValueOrDefault(id);
    }

    public void Save(Organization organization)
    {
        lock (_lock)
        {
            var all = Load();
            all[organization.Id] = organization;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(all.Values, JsonOptions));
        }
    }

    private Dictionary<Guid, Organization> Load()
    {
        if (!File.Exists(path))
            return [];

        var list = JsonSerializer.Deserialize<List<Organization>>(File.ReadAllText(path)) ?? [];
        return list.ToDictionary(t => t.Id);
    }
}
