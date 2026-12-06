namespace Nobet.Core.Topology;

public enum ServiceTier
{
    Edge,
    Service,
    Messaging,
    Data
}

public enum EdgeMode
{
    Sync,
    Async
}

public sealed record ServiceNode(
    string Id,
    string DisplayName,
    string RoleTr,
    string RoleEn,
    ServiceTier Tier,
    double BaseRps,
    double BaseP50Ms,
    double BaseP99Ms,
    double BaseErrorRate,
    double BaseSaturation,
    double LayoutX,
    double LayoutY);

public sealed record ServiceEdge(
    string From,
    string To,
    double Weight,
    EdgeMode Mode,
    int PropagationDelayTicks = 1);

public sealed class ServiceTopology
{
    public IReadOnlyList<ServiceNode> Nodes { get; }
    public IReadOnlyList<ServiceEdge> Edges { get; }

    private readonly Dictionary<string, ServiceNode> _byId;
    private readonly Dictionary<string, List<ServiceEdge>> _dependencies;
    private readonly Dictionary<string, List<ServiceEdge>> _callers;

    public ServiceTopology(IEnumerable<ServiceNode> nodes, IEnumerable<ServiceEdge> edges)
    {
        Nodes = nodes.ToList();
        Edges = edges.ToList();
        _byId = Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        _dependencies = Nodes.ToDictionary(n => n.Id, _ => new List<ServiceEdge>(), StringComparer.Ordinal);
        _callers = Nodes.ToDictionary(n => n.Id, _ => new List<ServiceEdge>(), StringComparer.Ordinal);

        foreach (var e in Edges)
        {
            if (!_byId.ContainsKey(e.From) || !_byId.ContainsKey(e.To))
                throw new ArgumentException($"Edge references unknown service: {e.From} -> {e.To}");
            _dependencies[e.From].Add(e);
            _callers[e.To].Add(e);
        }
    }

    public ServiceNode GetNode(string id) => _byId[id];
    public bool TryGetNode(string id, out ServiceNode? node) => _byId.TryGetValue(id, out node);

    /// <summary>Services that <paramref name="serviceId"/> calls (downstream dependencies).</summary>
    public IReadOnlyList<ServiceEdge> GetDependencies(string serviceId) => _dependencies[serviceId];

    /// <summary>Services that call <paramref name="serviceId"/> (upstream callers affected when it fails).</summary>
    public IReadOnlyList<ServiceEdge> GetCallers(string serviceId) => _callers[serviceId];

    /// <summary>
    /// Builds the longest affected propagation chain starting from a root cause node
    /// walking upstream toward callers that also exhibited anomalies.
    /// </summary>
    public IReadOnlyList<string> BuildImpactChain(string rootServiceId, IReadOnlySet<string> affectedServices)
    {
        var best = new List<string> { rootServiceId };
        var visited = new HashSet<string>(StringComparer.Ordinal) { rootServiceId };

        void Dfs(string current, List<string> path)
        {
            if (path.Count > best.Count)
                best = new List<string>(path);

            foreach (var edge in _callers[current].OrderByDescending(e => e.Weight))
            {
                if (!affectedServices.Contains(edge.From) || !visited.Add(edge.From))
                    continue;
                path.Add(edge.From);
                Dfs(edge.From, path);
                path.RemoveAt(path.Count - 1);
                visited.Remove(edge.From);
            }
        }

        Dfs(rootServiceId, new List<string> { rootServiceId });
        return best;
    }

    public static ServiceTopology CreateTelecomCloudDefault()
    {
        var nodes = new ServiceNode[]
        {
            new("edge-gateway", "Edge Gateway", "Giriş API & WAF", "Ingress API & WAF",
                ServiceTier.Edge, 1450, 8, 22, 0.002, 0.28, 120, 260),
            new("auth-service", "Auth & LDAP", "Kimlik & Oturum Doğrulama", "Identity & LDAP Auth",
                ServiceTier.Service, 920, 11, 28, 0.001, 0.24, 340, 100),
            new("billing-api", "Billing API", "Tarife & Fatura Sorgu", "Tariff & Billing API",
                ServiceTier.Service, 640, 16, 42, 0.002, 0.31, 340, 260),
            new("order-service", "Order Service", "Abonelik & Paket İşleme", "Subscription & Order Core",
                ServiceTier.Service, 510, 19, 48, 0.002, 0.34, 340, 420),
            new("notif-worker", "Notif Worker", "Asenkron Bildirim Kuyruğu", "Async Notification Worker",
                ServiceTier.Messaging, 430, 14, 35, 0.003, 0.29, 600, 460),
            new("smsc-router", "SMSC Router", "Telekom SMS / Push Yönlendirici", "Telecom SMS / Push Router",
                ServiceTier.Messaging, 390, 21, 55, 0.004, 0.33, 850, 460),
            new("payment-gw", "Payment GW", "Ödeme & POS Geçidi", "Payment & Clearing Gateway",
                ServiceTier.Service, 290, 28, 72, 0.003, 0.26, 600, 330),
            new("redis-cache", "Redis Cache", "Oturum & Hız Limiti Önbelleği", "Session & Rate-Limit Cache",
                ServiceTier.Data, 2100, 1.4, 4.5, 0.0005, 0.22, 600, 80),
            new("pg-replica", "Postgres Replica", "Okuma Replikası (RO)", "Read Replica (RO)",
                ServiceTier.Data, 1180, 6, 18, 0.0008, 0.30, 600, 200),
            new("pg-primary", "Postgres Primary", "Ana İşlem Veritabanı (RW)", "Primary Transactional DB (RW)",
                ServiceTier.Data, 980, 7, 21, 0.0008, 0.36, 850, 240),
        };

        var edges = new ServiceEdge[]
        {
            new("edge-gateway", "auth-service", 0.95, EdgeMode.Sync, 1),
            new("edge-gateway", "billing-api", 0.85, EdgeMode.Sync, 1),
            new("edge-gateway", "order-service", 0.90, EdgeMode.Sync, 1),
            new("edge-gateway", "redis-cache", 0.55, EdgeMode.Sync, 1),

            new("auth-service", "redis-cache", 0.90, EdgeMode.Sync, 1),
            new("auth-service", "pg-replica", 0.65, EdgeMode.Sync, 1),

            new("billing-api", "pg-replica", 0.92, EdgeMode.Sync, 1),
            new("billing-api", "pg-primary", 0.65, EdgeMode.Sync, 1),
            new("billing-api", "redis-cache", 0.45, EdgeMode.Sync, 1),

            new("order-service", "pg-primary", 0.98, EdgeMode.Sync, 1),
            new("order-service", "payment-gw", 0.90, EdgeMode.Sync, 1),
            new("order-service", "notif-worker", 0.55, EdgeMode.Async, 1),

            new("notif-worker", "smsc-router", 0.95, EdgeMode.Sync, 1),
            new("notif-worker", "pg-primary", 0.72, EdgeMode.Sync, 1),

            new("pg-replica", "pg-primary", 0.82, EdgeMode.Async, 2),
        };

        return new ServiceTopology(nodes, edges);
    }
}
