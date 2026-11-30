using System.Xml.Linq;
using CaDesk.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Npgsql;

namespace CaDesk.Api.Configuration;

/// <summary>
/// Persists ASP.NET Core Data Protection XML keys in PostgreSQL (dp_keys, owned by cadesk_owner)
/// so stateless containers on free PaaS (Render, Cloud Run, Koyeb) or multi-pod deployments never
/// lose MFA or SecretStore decryption keys across restarts.
/// </summary>
public sealed class PostgresDataProtectionKeyRepository(DatabaseOptions db) : IXmlRepository
{
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var conn = new NpgsqlConnection(db.OwnerConnectionString);
        conn.Open();
        using var cmd = new NpgsqlCommand("select xml from dp_keys order by created_at", conn);
        using var reader = cmd.ExecuteReader();
        var elements = new List<XElement>();
        while (reader.Read())
        {
            elements.Add(XElement.Parse(reader.GetString(0)));
        }
        return elements.AsReadOnly();
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        using var conn = new NpgsqlConnection(db.OwnerConnectionString);
        conn.Open();
        using var cmd = new NpgsqlCommand("""
            insert into dp_keys (id, friendly_name, xml, created_at)
            values (@id, @name, @xml, now())
            on conflict (friendly_name) do update set xml = excluded.xml
            """, conn);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("name", friendlyName);
        cmd.Parameters.AddWithValue("xml", element.ToString(SaveOptions.DisableFormatting));
        cmd.ExecuteNonQuery();
    }
}
