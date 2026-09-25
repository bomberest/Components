namespace Anvelop.Components
{
    /// <summary>Lower values appear first within a group. Keep this property free of Unity API calls.</summary>
    public interface IComponentOrder
    {
        int Order { get; }
    }
}
