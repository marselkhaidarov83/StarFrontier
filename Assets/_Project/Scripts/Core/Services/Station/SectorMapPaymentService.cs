using System;
using System.Collections.Generic;
using System.Linq;

// One payment window is bound to one session, one ranger base and one specific map.
public sealed class SectorMapPaymentService : IStationCardService
{
    // Provisional campaign prices from SF_PROGRESSION_ECONOMY_V0_1, indexed by sector order.
    private static readonly (int credits, int astralites, int diamonds)[] Prices =
    {
        default, default, (0, 0, 0), (2600, 13, 130), (2900, 15, 145), (3300, 17, 165),
        (3800, 19, 190), (4200, 21, 210), (4700, 24, 235), (5000, 25, 250), (5500, 28, 275)
    };

    private readonly IGameSessionService _session;
    private readonly GameRuntimeState _state;
    private readonly IStationCardService _stations;
    private readonly StartingPathService _path;
    private readonly SimpleEventBus _events;
    private readonly IReadOnlyList<SectorConfig> _sectors;
    private readonly SectorConfig _target;
    private readonly string _systemId, _stationId;
    private string _ticket, _signature, _option;

    public int Order => _target?.Order ?? 0;
    private (int credits, int astralites, int diamonds) Price => _target?.UseBalanceMapPrice == true
        ? (_target.MapCredits, _target.MapAstralites, _target.MapDiamonds)
        : Prices[Order];
    public bool IsZeroCost => Order > 0 && Price == (0, 0, 0);
    public string ControlNotice { get; private set; }

    public SectorMapPaymentService(IGameSessionService session, IConfigService config, IStationCardService stations,
        StartingPathService path, SimpleEventBus events)
    {
        _session = session;
        _state = session.State;
        _stations = stations;
        _path = path;
        _events = events;
        _systemId = _state.Player.CurrentSystemId;
        _stationId = _state.Player.CurrentStationId;
        _sectors = config.GetAllSectors();
        _target = NextSector();
    }

    private SectorConfig NextSector()
    {
        var galaxy = _state.Galaxy;
        int level = galaxy.GalaxyLevel;
        if (level >= 10) return null;
        // Reject gaps or a stale offer before charging the player.
        for (int order = 1; order <= level + 1; order++)
        {
            var config = _sectors.FirstOrDefault(s => s != null && s.Order == order);
            if (config == null) return null;
            var sector = galaxy.Sectors.Find(s => s != null && s.SectorId == config.Id);
            if (sector == null || sector.IsUnlocked != (order <= level)) return null;
            if (order == level + 1) return config;
        }
        return null;
    }

    public StationCardSnapshot GetCard(string systemId) => systemId == _systemId ? _stations.GetCard(systemId) : null;

    public bool CanOpen(StationCardSnapshot card) =>
        ReferenceEquals(_state, _session.State) && _path.SectorMapsAvailable &&
        _state.Player.CurrentSystemId == _systemId && card?.Station != null && card.IsInside &&
        card.Station.ConfigId == _stationId && card.Station.StationType == StationType.RangerBase &&
        card.Station.CanDock && !card.Station.ConfigMissing && !card.IsCaptured &&
        _target != null && NextSector() == _target && (!_path.GuideSectorMap || Order == 2);

    private bool HasControl()
    {
        var galaxy = _state.Galaxy;
        int total = 0;
        int controlled = 0;
        foreach (var sector in _sectors)
        {
            if (sector == null || !galaxy.Sectors.Exists(r => r?.SectorId == sector.Id && r.IsUnlocked)) continue;
            if (sector.Systems == null) return false;

            total += sector.Systems.Length;
            foreach (var system in sector.Systems)
            {
                if (system == null) continue;
                var runtime = galaxy.Systems.Find(r => r?.SystemId == system.Id);
                if (runtime != null && runtime.SystemStatus != StarSystemStatus.Captured) controlled++;
            }
        }
        ControlNotice = $"В открытых секторах под контролем союзников {controlled} из {total} систем. Требуется 80%.";
        return total > 0 && controlled * 5 >= total * 4;
    }

    public IReadOnlyList<StationActionOffer> GetOffers(string systemId)
    {
        var card = GetCard(systemId);
        if (!CanOpen(card)) return Array.Empty<StationActionOffer>();
        bool control = HasControl();
        var price = Price;
        StationActionOffer Offer(string id, params StationPaymentCostSnapshot[] costs)
        {
            var quote = new StationOperationRuntimeState { Kind = StationOperationKind.Upgrade,
                TargetLevel = Order, PaymentOptionId = id, PaidCosts = costs };
            string reason = control ? string.Empty : "SectorControl";
            if (control && !IsZeroCost) StationPaymentRules.CanAfford(_state.Player, quote, out reason);
            return new StationActionOffer { SystemId = systemId, StationId = _stationId,
                Level = card.Station.Level, Damage = card.Damage, Kind = StationOperationKind.Upgrade,
                OptionId = id, Quote = quote, UnavailableReason = reason };
        }
        return new[] {
            Offer("resources", new StationPaymentCostSnapshot { Resource = StationPaymentResource.Credits, Amount = price.credits },
                new StationPaymentCostSnapshot { Resource = StationPaymentResource.Astralites, Amount = price.astralites }),
            Offer("diamonds", new StationPaymentCostSnapshot { Resource = StationPaymentResource.Diamonds, Amount = price.diamonds })
        };
    }

    public void CancelConfirmation() => _ticket = _signature = _option = null;

    public bool Prepare(string systemId, StationOperationKind kind, string optionId,
        out StationActionConfirmation confirmation, out string reason)
    {
        CancelConfirmation();
        confirmation = null;
        var offer = GetOffers(systemId).FirstOrDefault(o => o.Kind == kind && o.OptionId == optionId);
        reason = offer?.UnavailableReason ?? "ConfirmationExpired";
        if (offer?.Available != true) return false;
        _ticket = Guid.NewGuid().ToString("N");
        _signature = offer.Signature();
        _option = optionId;
        confirmation = new StationActionConfirmation { TicketId = _ticket, Offer = offer };
        return true;
    }

    public bool Confirm(string ticketId, out string reason)
    {
        reason = "ConfirmationExpired";
        if (_ticket == null || ticketId != _ticket) return false;
        string option = _option, signature = _signature;
        CancelConfirmation();
        var offer = GetOffers(_systemId).FirstOrDefault(o => o.OptionId == option);
        if (offer?.Available != true || offer.Signature() != signature) return false;
        var galaxy = _state.Galaxy;
        var sector = galaxy.Sectors.Find(r => r?.SectorId == _target.Id);
        if (sector == null || sector.IsUnlocked || _target.Systems == null || _target.Systems.Length == 0) return false;
        var systems = _target.Systems.Select(s => s == null ? null : galaxy.Systems.Find(r => r?.SystemId == s.Id)).ToArray();
        if (systems.Any(s => s == null)) return false;
        var player = _state.Player;
        int previousCredits = player.Credits;
        int previousDiamonds = player.Diamonds;
        var before = PlayerAnalyticsSafe.Capture();
        if (!IsZeroCost && !StationPaymentRules.TrySpend(player, offer.Quote, out reason)) return false;

        sector.IsUnlocked = true;
        foreach (var system in systems) system.IsDiscovered = true;
        PlayerAnalyticsSafe.Track(PlayerAnalyticsAction.SectorUnlocked, true,
            contentId: sector.SectorId, quantity: Order, before: before);
        _path.OnSectorMapPurchased(Order);
        _events.PublishSafely(new SectorUnlockedEvent(sector.SectorId), _ => { });
        if (player.Credits != previousCredits)
            _events.PublishSafely(new CreditsChangedEvent(player.Credits), _ => { });
        if (player.Diamonds != previousDiamonds)
            _events.PublishSafely(new DiamondsChangedEvent(player.Diamonds), _ => { });
        _events.PublishSafely(new SaveNeedEvent("sector_map_" + Order), _ => { });
        reason = string.Empty;
        return true;
    }
}
