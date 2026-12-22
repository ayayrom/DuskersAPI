using System.Collections.Generic;
using BoardEditor;
using HarmonyLib;

namespace DuskersAPI
{
    public static partial class Boards
    {
        /// <summary>Assign a validated design to a map encounter before boarding.</summary>
        public static ActionResult Apply(DungeonInfo ship, ShipBoard board) => GameActions.Run("board.apply", ship, () =>
        {
            if (ship == null || board == null) return ActionResult.Reject("Choose a derelict and a board.");
            if (World.IsLoaded || GameEditorScript.Instance != null || GalaxyMapManager.Instance == null)
                return World.Blocked("Apply a design on the galaxy map.");
            var errors = board.Validate();
            if (errors.Length != 0) return ActionResult.Reject(string.Join(" / ", errors));

            // The native loader builds into one static scratch grid. The editor
            // and other map encounters may still own the previous instance.
            var previous = DesignedDungeonManager.tiles;
            try
            {
                List<IGEObject> objects = null;
                List<DesignedDungeonManager.MetaData> metadata = null;
                DesignedDungeonManager.InitializeTiles();
                if (!DesignedDungeonManager.LoadBoardFromXml(board.ToXml(), ref objects, ref metadata) ||
                    objects == null || objects.Count != board.Parts.Length)
                    return ActionResult.Reject("The game could not load every board object.");
                AccessTools.PropertySetter(typeof(DungeonInfo), "designedBoardObjects").Invoke(ship, new object[] { objects });
                ship.designedShipTileData = DesignedDungeonManager.tiles;
                ship.metaDataList = metadata;
                ship.IsDesignedShip = true;
                return ActionResult.Success;
            }
            finally { DesignedDungeonManager.tiles = previous; }
        });
    }
}
