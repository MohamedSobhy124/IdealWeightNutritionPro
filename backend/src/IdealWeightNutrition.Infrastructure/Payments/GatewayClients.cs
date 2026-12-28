using IdealWeightNutrition.Utility;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>
/// One client per payment gateway for the whole app, so that connections are used again. A client is
/// made when it is first needed: a gateway that is switched off does not need valid settings.
/// </summary>
internal sealed class GatewayClients
{
    private readonly Lazy<GeideaHelper> _geidea;
    private readonly Lazy<TamaraHelper> _tamara;
    private readonly Lazy<TappyHelper> _tabby;

    public GatewayClients(
        IOptions<GeideaSettings> geidea,
        IOptions<TamaraSettings> tamara,
        IOptions<TappySettings> tabby)
    {
        _geidea = new(() => new GeideaHelper(geidea.Value));
        _tamara = new(() => new TamaraHelper(tamara.Value));
        _tabby = new(() => new TappyHelper(tabby.Value));
    }

    public GeideaHelper Geidea => _geidea.Value;
    public TamaraHelper Tamara => _tamara.Value;
    public TappyHelper Tabby => _tabby.Value;
}
