using System.Text.Json;
using CaDesk.Application.EInvoicing;
using CaDesk.Domain.EInvoicing;
using Xunit;

namespace CaDesk.UnitTests;

/// <summary>
/// The web app sends and shows choices by name ("Audited"). An enum without a string converter is refused by the
/// API with "The request could not be read", so every enum that crosses the API has to be written and read by name.
/// </summary>
public class ApiChoiceNamesTests
{
    // The e-invoicing screens send the portal's own number codes.
    private static readonly Type[] SentAsNumbers =
    [
        typeof(EInvoiceDocType), typeof(EInvoiceSupplyType), typeof(EInvoiceStatus), typeof(EwbSupplyType),
        typeof(EwbSubSupplyType), typeof(EwbTransportMode), typeof(EwbVehicleType), typeof(EwbStatus),
    ];

    private static IEnumerable<Type> ApiEnums()
    {
        var types = typeof(PrepareEInvoiceRequest).Assembly.GetTypes()
            .Where(t => t.Name.EndsWith("Request", StringComparison.Ordinal) || t.Name.EndsWith("Dto", StringComparison.Ordinal));
        return types.SelectMany(t => t.GetProperties())
            .Select(p => Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType)
            .Where(t => t.IsEnum && t.Namespace!.StartsWith("CaDesk.", StringComparison.Ordinal))
            .Distinct();
    }

    [Fact]
    public void Every_choice_the_api_uses_is_read_and_written_by_name()
    {
        var enums = ApiEnums().Except(SentAsNumbers).ToList();
        Assert.True(enums.Count > 40, $"only {enums.Count} enums found: the search is broken");

        var numeric = enums.Where(e =>
        {
            var value = Enum.GetValues(e).GetValue(0)!;
            return JsonSerializer.Serialize(value, e, JsonSerializerOptions.Web) != $"\"{value}\"";
        }).Select(e => e.Name).Order().ToList();

        Assert.True(numeric.Count == 0, "Not sent by name: " + string.Join(", ", numeric));
    }
}
