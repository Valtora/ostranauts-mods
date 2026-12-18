using System.Collections.Generic;

namespace ShipsWater
{
    // The ships this mod treats as the player's: every loaded ship the player's character owns.
    //
    // Up to v0.16.7 every tick used CrewSim.coPlayer.ship, the ship the captain is standing on. A
    // character belongs to whichever ship's tile they stand on (Pathfinder moves them across with
    // RemoveCO/AddCO the moment they step onto another ship), so while the captain was on a docked
    // station, a derelict or out on EVA, the player's own ship got no plumbing, recycling or hygiene
    // tick at all: fountains were not restocked after their single serving, so crew aboard could run
    // dry with full tanks, and the per-ship pass ran on whatever the captain stood on instead.
    //
    // Ownership is the game's own test for "the player's ships" (its AI checks
    // CrewSim.coPlayer.aMyShips). Loaded (CrewSim.GetAllLoadedShips: Edit or Full load, removed again
    // by Ship.Destroy, which SaveToShallow also goes through) limits it to ships whose objects exist
    // in the scene. Stations are never included, owned or not: they get the free mains pass
    // (Plumbing.RunMains), and a station on both passes would have its sink drained and restocked
    // every tick. If no owned ship is loaded (the player owns none, or a transit trip left theirs
    // behind), the ship the captain stands on counts unless it is a station, as it always did.
    internal static class PlayerShips
    {
        internal static List<Ship> Loaded()
        {
            List<Ship> ships = new List<Ship>();
            CondOwner player = CrewSim.coPlayer;
            if (player == null)
            {
                return ships;
            }
            List<Ship> loaded = CrewSim.GetAllLoadedShips();
            if (loaded != null)
            {
                foreach (Ship ship in loaded)
                {
                    if (Usable(ship) && player.OwnsShip(ship.strRegID) && !ships.Contains(ship))
                    {
                        ships.Add(ship);
                    }
                }
            }
            if (ships.Count == 0 && Usable(player.ship))
            {
                ships.Add(player.ship);
            }
            return ships;
        }

        // A live ship that is not a station. IsStation(true) skips the docking-port check, so it also
        // catches station modules with no ports of their own.
        private static bool Usable(Ship ship)
        {
            return ship != null && !ship.bDestroyed && !ship.IsStation(true) && !ship.IsSubStation();
        }

        internal static bool Contains(Ship ship)
        {
            return ship != null && Loaded().Contains(ship);
        }
    }
}
