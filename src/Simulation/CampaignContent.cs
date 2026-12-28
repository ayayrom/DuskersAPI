using System;
using System.IO;

namespace DuskersAPI
{
    /// <summary>Shared equipment, story progress and session cargo.
    /// Only a temporary session profile can accept incoming content.</summary>
    public static class CampaignContent
    {
        public const int MaxBytes = 524288;
        private const int Format = 1;

        public static byte[] Capture() => Write(false);
        public static byte[] CaptureClocks() => Write(true);

        private static byte[] Write(bool clocks)
        {
            GameThread.Require();
            using (var data = new MemoryStream())
            using (var w = new BinaryWriter(data))
            {
                w.Write(Format);
                w.Write(clocks);
                if (clocks) Loadout.WriteClocks(w, Equipment.Current);
                else
                {
                    Loadout.WriteShared(w, Equipment.Current);
                    Stories.WriteShared(w);
                }
                if (data.Length > MaxBytes) throw new InvalidDataException("Too much shared campaign content.");
                return data.ToArray();
            }
        }

        /// <summary>Replace the public inventory and story fields without replaying rewards.
        /// Returns true when story progress changed. Persist the inventory on host promotion.</summary>
        public static bool Restore(byte[] content, bool persistInventory = false) =>
            Read(content, false, persistInventory);

        /// <summary>Apply the frequent active and cooldown clock update separately from campaign history.</summary>
        public static void RestoreClocks(byte[] clocks, bool persistInventory = false) =>
            Read(clocks, true, persistInventory);

        /// <summary>Refresh the player inventory rebuilt from a fleet snapshot on the session map.
        /// Keep its current capacity without issuing a gameplay resize action.</summary>
        public static void RefreshCargo()
        {
            RequireSession();
            Cargo.RefreshFromSnapshot();
        }

        private static void RequireSession()
        {
            GameThread.Require();
            if (SessionProfile.Current?.IsActive != true)
                throw new InvalidOperationException("Shared content requires an active temporary profile.");
        }

        private static bool Read(byte[] data, bool clocks, bool persist)
        {
            RequireSession();
            if (data == null || data.Length > MaxBytes) throw new InvalidDataException("Invalid campaign content size.");
            using (var r = new BinaryReader(new MemoryStream(data, false)))
            {
                if (r.ReadInt32() != Format || r.Flag() != clocks)
                    throw new InvalidDataException("Unexpected campaign content format.");
                var bag = Equipment.Current;
                var apply = clocks ? Loadout.PrepareClocks(r, bag) : Loadout.PrepareShared(r, bag);
                var stories = clocks ? null : Stories.PrepareShared(r);
                r.End();
                bool changed = stories?.Invoke() == true;
                apply();
                if (persist && bag != null)
                {
                    bag.MarkDirty();
                    bag.Flush();
                }
                return changed;
            }
        }
    }
}
