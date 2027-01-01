using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Smartclean.Application.Interfaces.MarketIntelligence;
using Smartclean.Contracts.DTO.MarketIntelligence;

namespace Smartclean.Application.Services.MarketIntelligence;

// Fictional repeatable inputs, not external provider results. Only the record key
// changes by calendar week; the organization and site UUIDs remain stable.
public sealed class SyntheticMarketDataSource : IMarketDataSource
{
    public string Code => "synthetic";

    public Task<MarketImportRequest> CollectSyntheticWeekAsync(DateOnly weekStart,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (weekStart.DayOfWeek!=DayOfWeek.Monday)
            throw new MarketFailure(400,"Synthetischer Wochenlauf beginnt am Montag.");
        var week=weekStart.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        string[] regions=["gifhorn","wolfsburg","braunschweig","hannover"];
        var rows=regions.Select(region=>new MarketImportRow(
            Key("organization:"+region),Key("site:"+region),Key("record:"+region+":"+week),
            "Fiktiver Wochen-Kandidat "+region,"office",region,"Fiktives Testbüro","Fiktiver Testort",
            "https://"+region+".example.invalid",null,"Synthetisches Wochen-Fixture "+week)).ToArray();
        return Task.FromResult(new MarketImportRequest(Code,true,rows));
    }

    private static Guid Key(string value) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("smartclean-market-fixture-v1:"+value)).AsSpan(0,16));
}
