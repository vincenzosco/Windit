using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Phone.Shell;
using Windit.Logging;

namespace Windit.Util
{
    /// <summary>
    /// Native live-tile support (ShellTile / StandardTileData), the WP8.1
    /// Silverlight way of showing front-page activity on the Start screen.
    /// </summary>
    public static class LiveTile
    {
        public static void UpdateFrontPage(int newPosts)
        {
            try
            {
                var tile = ShellTile.ActiveTiles.FirstOrDefault();
                if (tile == null) return;

                var data = new StandardTileData
                {
                    Title = "Windit",
                    BackTitle = "Windit",
                    BackContent = newPosts > 0
                        ? newPosts + " nuovi post in home"
                        : "front page aggiornata",
                    Count = newPosts > 0 ? newPosts : 0
                };
                tile.Update(data);

                AppLog.Write(LogLevel.Debug, "tile", "live_tile_updated",
                    "native ShellTile updated", AppLog.NewData("newPosts", newPosts));
            }
            catch (Exception ex)
            {
                AppLog.W("tile", "live_tile_failed", ex.Message);
            }
        }
    }
}