using Avalonia.Interactivity;
using KillerFamily.Compat;
using FocusArgs = KillerFamily.Compat.KeyboardFocusChangedEventArgs;

namespace KillerShot;

/// <summary>
/// The shared files take a lost keyboard focus as a RoutedEventArgs (Usings.cs), and the kit hands its
/// own wrapper to the handlers. This lets the generated pages hook the one to the other.
/// </summary>
internal static class FocusEvents
{
    extension(EventHook<FocusArgs>)
    {
        public static EventHook<FocusArgs> operator +(EventHook<FocusArgs> hook, Action<object, RoutedEventArgs> handler)
        {
            Action<object, FocusArgs> pass = (sender, _) => handler(sender, new RoutedEventArgs());
            return hook + pass;
        }
    }
}
