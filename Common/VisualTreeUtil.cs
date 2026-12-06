using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace DesktopIsland.Common;

public static class VisualTreeUtil
{
    /// <summary>Есть ли среди предков element (включая сам) подходящий под predicate. Обход останавливается на stop.</summary>
    public static bool HasAncestor(
        DependencyObject? element,
        Func<DependencyObject, bool> predicate,
        DependencyObject? stop = null)
    {
        while (element is not null && !ReferenceEquals(element, stop))
        {
            if (predicate(element))
                return true;

            element = VisualTreeHelper.GetParent(element);
        }

        return false;
    }
}