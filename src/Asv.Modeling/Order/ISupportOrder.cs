namespace Asv.Modeling;

/// <summary>
/// Exposes an integer sort order for an object.
/// </summary>
public interface ISupportOrder
{
    /// <summary>
    /// Gets the sort order value.
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Compares <see cref="ISupportOrder"/> instances by <see cref="Order"/> in ascending order,
    /// placing <see langword="null"/> before non-null instances.
    /// </summary>
    public class Comparer : IComparer<ISupportOrder>
    {
        /// <summary>
        /// Gets the shared ascending <see cref="ISupportOrder"/> comparer instance.
        /// </summary>
        public static IComparer<ISupportOrder> Instance { get; } = new Comparer();

        /// <inheritdoc />
        public int Compare(ISupportOrder? x, ISupportOrder? y)
        {
            if (ReferenceEquals(x, y))
                return 0;
            if (y is null)
                return 1;
            if (x is null)
                return -1;
            return x.Order.CompareTo(y.Order);
        }
    }
}
