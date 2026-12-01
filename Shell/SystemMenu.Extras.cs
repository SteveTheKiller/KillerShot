using System.Collections.Generic;

namespace KillerShot.Shell
{
    // APP-OWNED: KillerShot's side of the family window card (Shell/SystemMenu.cs).
    public partial class MainWindow
    {
        // The toolbar toggle takes the first free spot before Close, as it does on KillerPDF's card, filled while
        // the toolbar shows. With the toolbar hidden, the toolbar's own right-click card is gone with it, and this
        // card is still a right-click away. E700 is the three-bar menu glyph KillerPDF's tile uses.
        // The Files tabs tile takes the free spot in the second row, as KillerScan's does (TitleBarTabs.cs).
        partial void AddSystemMenuTiles(List<List<KillerFamily.Controls.CardTile>> groups)
        {
            groups[1].Add(TabsInTitleTile());
            groups[2].Insert(0, new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE700), Loc("Str_Toolbar_Show"), "Alt+M", ToggleToolbarHidden)
            {
                Checked = !_toolbarHidden,
            });
        }
    }
}
