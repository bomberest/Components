namespace Anvelop.Components
{
    /// <summary>
    /// Groups components before ordering by Order and type name. Empty groups appear first.
    /// Keep this property free of Unity API calls.
    /// </summary>
    public interface IComponentGroup
    {
        string Group { get; }
    }
}
