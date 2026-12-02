namespace EtherealStele
{
    public sealed record Signed<T>(T Message, string Signature) where T : class;
}
