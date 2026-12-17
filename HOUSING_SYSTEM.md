# Player Housing Prototype

The Coronet Housing Terminal provides small, medium, and large house deeds for
free. Use a deed from the inventory, then click
clear, level ground within 25 meters to place the house. Garage, starport,
shuttleport, and active delivery or recharge pad footprints must remain clear;
houses cannot be placed or rotated over them.
The small house has an 8 x 8 x 4 unit interior; its exterior walls measure
9 x 9 units, plus the roof overhang. Existing small houses expand in place when
reloaded, so nearby objects may overlap the enlarged structure.

Each house starts with an empty maintenance account. While inside their house,
the owner uses the "Open house management" HUD button (below the floor lock
button) to deposit or withdraw credits, rename it, rotate it 90 degrees,
or remove it. Removal returns the deed and remaining maintenance balance;
the owner needs room in their inventory for the deed. Rotation requires clear
space. The house displays its name and owner above a glowing door marker. Its
sliding door makes a sliding sound while moving, a steam sound when it opens,
and a locking sound once it closes. It opens when the owner approaches and
closes when they leave. Houses start private; the owner can switch access
between private (only the owner can open the door) and public (any player can
open it by approaching). The access setting is saved with the house.
While a player is inside, the roof and the two camera-facing walls are hidden
only for that player; their colliders remain in place.

Small houses have an 8 x 8 floor grid. Click a tile from inside the house to
select it and open its build panel. While inside, the owner can lock or unlock
all floor tiles using the on-screen button. Locked tiles cannot be selected
or used for building; the lock state is saved with the house.
The owner can build one MT-01 Medical
Terminal per unoccupied, unobstructed tile for 1,000 wallet credits. The
terminal has a glowing red screen and a nameplate. It restores 4 Health and
4 Action per second to any non-incapacitated player inside the house within
the 2-meter action-ring radius; multiple terminals do not stack. Normal Action
and Mind regeneration still applies, but the terminal does not restore Mind.
Built terminals persist with the house, rotate with it, and are lost without a
refund when the house is removed or destroyed.

The owner can also build a Storage Terminal on an empty, unobstructed small
house tile for 1,000 credits. Click it from within 2 meters to transfer entire
stacks between the inventory and its 50 storage slots (up to 99 items per stack).
Only the owner can access it. Each terminal has separate contents, saved with
the house. Removing the house or losing it to unpaid maintenance destroys all
stored items.

Every house has a light cube on each interior wall, initially set to dim.
Anyone inside can click a cube to adjust its brightness independently from 0
(off) to 10. Wall-light settings persist with the house and rotate with it.
The cubes remain visible when the local wall cutaway is active.

Maintenance is charged once per 24 hours of real time, including while the host
is offline: 100 credits per day for a small house, 250 for a medium house, and
500 for a large house. When the account cannot cover a daily charge, the house
takes 10% damage. At 100% damage, it is destroyed.

Placed houses, names, rotation, account balances, condition, ownership, and upkeep timestamps
are saved in the host's existing local JSON save. The host restores and
synchronizes houses when players join; this prototype does not yet provide
central MMO-scale persistence.

## City buildings

Coronet creates a public row of five city buildings north of the starting area:
Cantina, Medical Center, Bank, Bazaar, and City Hall. They use the small-house
interior layout, including the floor-tile grid, sliding entrance, and wall
lights. Their doors open for any approaching player, and the Medical Center
includes a medical terminal that treats wounds. These fixed city buildings are
created from the scene at runtime; they are not player-owned or stored in the
housing save. They have distinct exterior colors, repeated tower windows and
floor bands, and heights from 18 to 38 units. Some tower windows glow warmly
while others remain dark, suggesting rooms with their lights on. Each tower has
a rooftop pole topped by a flashing orange beacon. Their ground-floor tile
layouts differ by building: cross-shaped Cantina, T-shaped Medical Center,
clipped-corner Bank, L-shaped Bazaar, and H-shaped City Hall. The upper tower
levels are visual façades; only the tiled ground floor is currently enterable.
Lightweight, solid exterior buildings form street blocks across the whole map,
with space for roads and doors facing the roadside. Buildings thin out toward
the map edge, some blocks are left empty, and nothing is built on garages,
landing pads, existing structures or the spawn area. These
decorative buildings do not have enterable interiors. They have front and rear
windows; about a third are lit and glow warmly at night. Roads are about 32-36
units (north-south) and 30 units (east-west) wide, with a row of floating glow
cubes down the centre of each street. Seven empty plaza blocks hold extra
vehicle and repair garages (placed in `Coronet.unity`) plus crafting, power cube
and housing terminals.
