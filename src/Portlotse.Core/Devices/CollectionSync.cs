using System.Collections.ObjectModel;

namespace Portlotse.Core.Devices;

/// <summary>Updates a bound collection with as few changes as possible.</summary>
public static class CollectionSync
{
    /// <summary>
    /// Makes <paramref name="collection"/> equal to <paramref name="target"/> by removing, moving and inserting items.
    /// Items that stay are not touched, so the list keeps their selection and the scroll position.
    /// </summary>
    public static void Apply<T>(ObservableCollection<T> collection, IReadOnlyList<T> target)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(target);

        var wanted = target.ToHashSet<T>(ReferenceEqualityComparer.Instance);
        for (var i = collection.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(collection[i]))
            {
                collection.RemoveAt(i);
            }
        }

        for (var i = 0; i < target.Count; i++)
        {
            if (i < collection.Count && ReferenceEquals(collection[i], target[i]))
            {
                continue;
            }

            var current = collection.IndexOf(target[i]);
            if (current >= 0)
            {
                collection.Move(current, i);
            }
            else
            {
                collection.Insert(i, target[i]);
            }
        }
    }
}
