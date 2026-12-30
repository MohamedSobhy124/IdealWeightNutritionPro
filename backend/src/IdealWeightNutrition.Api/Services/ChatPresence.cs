using IdealWeightNutrition.Application.Abstractions;

namespace IdealWeightNutrition.Api.Services;

/// <summary>The live connections of this server, which is where all requests for the shop arrive.</summary>
public sealed class ChatPresence : IChatPresence
{
    private readonly object _lock = new();
    private readonly HashSet<string> _staff = [];
    private readonly Dictionary<string, (int Conversation, string? Page)> _customers = [];

    public bool StaffOnline
    {
        get { lock (_lock) return _staff.Count > 0; }
    }

    public bool CustomerOnline(int conversationId)
    {
        lock (_lock) return _customers.Values.Any(c => c.Conversation == conversationId);
    }

    public string? CustomerPage(int conversationId)
    {
        lock (_lock) return _customers.Values.LastOrDefault(c => c.Conversation == conversationId).Page;
    }

    internal bool IsStaff(string connection)
    {
        lock (_lock) return _staff.Contains(connection);
    }

    internal int? ConversationOf(string connection)
    {
        lock (_lock) return _customers.TryGetValue(connection, out var customer) ? customer.Conversation : null;
    }

    /// <summary>True when this is the first staff member.</summary>
    internal bool AddStaff(string connection)
    {
        lock (_lock) return _staff.Add(connection) && _staff.Count == 1;
    }

    internal void AddCustomer(string connection, int conversationId, string? page)
    {
        lock (_lock) _customers[connection] = (conversationId, ChatPages.PageOf(page));
    }

    /// <summary>True when the last staff member left.</summary>
    internal bool Remove(string connection)
    {
        lock (_lock)
        {
            _customers.Remove(connection);
            return _staff.Remove(connection) && _staff.Count == 0;
        }
    }
}
