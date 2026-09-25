namespace Anvelop.Components
{
    /// <summary>
    /// Groups components before ordering by Order and type name. Ungrouped components appear last.
    /// Keep this property free of Unity API calls.
    /// </summary>
    public interface IComponentGroup
    {
        string Group { get; }
    }
}
