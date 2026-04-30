using System.Collections.ObjectModel;

namespace ImageViewer_AVN.Utilities;

public static class ObservableCollectionExtensions
{
    public static void RemoveById<T>(
        this ObservableCollection<T> collection,
        Func<T, bool> predicate)
    {
        var item = collection.FirstOrDefault(predicate);
        if (item != null)
        {
            collection.Remove(item);
        }
    }
}