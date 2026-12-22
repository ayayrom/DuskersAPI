using System;
using System.Collections.Generic;
using System.IO;
using BoardEditor;
using HarmonyLib;

namespace DuskersAPI
{
    public static partial class Boards
    {
        public static bool EditorOpen => GameEditorScript.Instance != null && Table.Instance != null &&
            Table.Instance.IsInEditorMode && Table.Instance.tiles != null;

        public static ShipBoard ReadEditor() => EditorOpen ? ShipBoard.Capture(Table.Instance.boardObjects,
            Table.Instance.metaDataList) : null;

        public static ShipBoard Read(DungeonInfo ship) => ship == null || !ship.IsDesignedShip ||
            ship.designedBoardObjects == null ? null : ShipBoard.Capture(ship.designedBoardObjects, ship.metaDataList);

        public static ActionResult SetBrush(int size) => GameActions.Run("editor.brush", size, () =>
        {
            if (!EditorOpen) return World.Blocked("Open the board editor.");
            if (size < 1 || size > ShipBoard.Rows) return ActionResult.Reject("Invalid brush size.");
            GameEditorScript.Instance.SetPaintBrush(size);
            return ActionResult.Success;
        });

        /// <summary>Replace the unsaved draft in the native editor. Capture it with ReadEditor for undo.</summary>
        public static ActionResult ReplaceDraft(ShipBoard board) => GameActions.Run("editor.replace", board, () =>
        {
            if (!EditorOpen) return World.Blocked("Open the board editor.");
            if (board == null) return ActionResult.Reject("Supply a board.");
            string[] errors = board.Validate();
            if (errors.Length != 0) return ActionResult.Reject(string.Join(" / ", errors));
            var editor = GameEditorScript.Instance;
            string xml = board.ToXml();
            List<DesignedDungeonManager.MetaData> metadata = null;
            AccessTools.Method(typeof(GameEditorScript), "InitEmptyBoard").Invoke(editor, null);
            if (!Table.Instance.LoadBoardFromXml(xml, ref metadata)) return World.Blocked("Could not open board.");
            Table.Instance.metaDataList = metadata;
            AccessTools.Method(typeof(GameEditorScript), "ConfigureObjectsForEditor").Invoke(editor, null);
            return ActionResult.Success;
        });
    }

    public sealed partial class ShipBoard
    {
        internal static ShipBoard Capture(List<IGEObject> objects, List<DesignedDungeonManager.MetaData> metadata)
        {
            var board = new ShipBoard();
            CopyMetadata(metadata, board.Metadata);
            var names = new Dictionary<IGEObject, string>();
            var used = new HashSet<string>();
            int sequence = 0;
            foreach (var item in objects)
            {
                if (item == null) continue;
                string id = item.ID;
                if (string.IsNullOrEmpty(id) || !used.Add(id))
                    do { id = "part" + ++sequence; } while (!used.Add(id));
                names.Add(item, id);
            }
            // Resolve all room references first, even in an unsaved editor draft.
            for (int pass = 0; pass < 2; pass++)
            foreach (var item in objects)
            {
                if (item == null || (item is GERoom) != (pass == 0)) continue;
                int x = (int)item.currentLLCorner.x, y = (int)item.currentLLCorner.y;
                string id = names[item];
                BoardPart part;
                if (item is GERoom room)
                    part = board.Room(id, x, y, room.Width, room.Height, room.settingPowerInletIndex);
                else
                {
                    bool door = item is GECorridor;
                    bool vertical = door && ((GECorridor)item).corridorLayout == GECorridor.CorridorLayoutEnum.Vert;
                    string first = null, second = null;
                    foreach (var link in item.linkedObjects)
                    {
                        if (!(link is GERoom) || !names.TryGetValue(link, out string name)) continue;
                        if (door && (vertical ? link.currentLLCorner.y > y : link.currentLLCorner.x > x)) second = name;
                        else first = name;
                    }
                    if (item is GECorridor corridor)
                        part = board.Add(new BoardPart(id, BoardKind.Corridor, x, y, 2, 2, first, second, vertical)
                            { StartingAirlock = corridor.isStartingAirlock });
                    else
                    {
                        string kind = item.objectType.ToString();
                        if (!Enum.IsDefined(typeof(BoardKind), kind)) throw new InvalidDataException("Unsupported device " + kind);
                        var bounds = item.GetBoundsAsRect();
                        int width = (int)(bounds.width - bounds.x), height = (int)(bounds.height - bounds.y);
                        part = board.Add(new BoardPart(id, (BoardKind)Enum.Parse(typeof(BoardKind), kind), x, y,
                            width, height, first, null, height > width));
                    }
                }
                CopyMetadata(item.metaDataList, part.Metadata);
            }
            return board;
        }

        private static void CopyMetadata(List<DesignedDungeonManager.MetaData> values, Dictionary<string, string> target)
        {
            if (values != null)
                foreach (var pair in values) target[pair.name] = pair.value;
        }
    }
}
