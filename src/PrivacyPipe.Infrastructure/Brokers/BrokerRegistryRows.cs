namespace PrivacyPipe.Infrastructure.Brokers;

internal sealed class BrokerOrganizationRow
{
    public string Id { get; init; } = "";
    public string Document { get; init; } = "";
}

internal sealed class BrokerAliasRow
{
    public string Key { get; init; } = "";
    public string OrganizationId { get; init; } = "";
}

internal sealed class BrokerSiteRow
{
    public string Id { get; init; } = "";
    public string OrganizationId { get; init; } = "";
    public string Host { get; init; } = "";
    public string Document { get; init; } = "";
}
