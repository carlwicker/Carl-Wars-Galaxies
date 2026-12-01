Vehicle Prototype
=================

Choose a name and species at the session login. The most recent selection is
remembered locally on this device; it is not an account or multiple-character
save. Press P in game to open the character sheet. Race is descriptive only:
it does not yet change the character's appearance or abilities.

Player position and facing are saved by the host every five seconds when
changed and when the player disconnects. Rejoining the same host restores the
last location. A player who left aboard a vehicle or shuttle returns aboard it
if it is available and has room, without another shuttle fare; otherwise they
return to clear terrain below or near their saved position. Saves belong to that host,
so joining a different host does not carry the location over. Existing saves
without a location use the normal starting position.

The starport has four ambient capsule NPCs walking around the landing pads.
Their paths use shared session time but they are visual placeholders: they
cannot be interacted with and do not avoid players or vehicles.
The starport has three landing pads for each starship type. Each pad is 5 meters
larger on every side than the matching ship: Scout 14 x 18 m, Freighter 18 x
22 m, Interceptor 15 x 17 m and Destroyer 30 x 90 m. Spawn a ship at the
starport terminal; it uses an available matching pad. A ship above a pad or an
obstacle on it blocks spawning there; the terminal reports when all three are
blocked. A newly spawned ship receives clearance for its pad, whose corner
lights flash yellow while it remains landed. A starship's rechargeable cubes
charge only while it is stationary, landed and fits within its own currently
authorized starport pad.
Each pad has a Starship Storage Terminal with a light cube and nameplate above it.
To store your landed, unoccupied starship, switch off its power, headlights,
and navigation lights, then select and click the terminal within the action circle. Newly
spawned starships belong to the spawning player; the first player to store an
older unowned starship claims it. Ships owned by someone else cannot be stored
or recalled by you. Use an empty, unreserved matching pad's terminal to recall
a stored ship. Its cargo, components, energy and damage are preserved, and it
automatically receives landing clearance so the pad flashes yellow and its
rechargeable cubes can charge. Stored ships persist in the host's save and do
not appear in the world until recalled. Ownership is host-local; clearance
remains session-only.
All terminals are grey with glowing green screens. Screens are decorative and
do not change how terminals are used.
When a starship without clearance is on or above a pad, its corner lights flash
red for everyone, even if another ship is cleared for that pad. The red warning
ends when the unauthorized ship leaves. Ship power and pilot occupancy do not
affect the lights.
Unused starport pad lights continuously flash white.
While piloting a starship, press C or select Communications to request a pad
from the nearest starport at any distance. The communications menu closes when
you request a pad, and the response appears on screen. An available matching
pad is reserved and its corner landing lights flash green for everyone until
the cleared ship lands, then flash yellow while it remains landed. The lights
return to green if it takes off, unless a ground vehicle or unauthorized ship
is on or above the pad, which always makes them flash red.
Once the current pilot has requested a pad and been assigned one, Request a
different landing pad becomes available. A new pilot must first request the
ship's existing clearance before changing it. If no alternative is available,
the current clearance remains unchanged; a successful switch starts a fresh
two-minute landing window.
The reservation prevents other clearance requests and ship spawns from using
that pad. Land within two minutes or clearance expires; after landing it stays
reserved until the ship leaves the pad or is destroyed. Clearance is session-only.
An unauthorized ship on or above a starport pad, or any player starship on or
above a shuttleport, gives its most recent pilot a warning, then costs that
player 100 credits every 5 seconds, even after they exit the ship. Credits can
become negative; delivery rewards reduce the debt. If that pilot disconnects,
each 5-second penalty instead damages the ship by 5% of its maximum chassis
integrity until it is destroyed. Enforcement stops when the ship leaves the
area or receives clearance for its starport pad. Scheduled shuttles are exempt.
Pilot attribution and penalty timers are session-only; saved credits and ship
damage persist.
Driving a ground vehicle on a shuttleport or starport pad also incurs a
100-credit fine after five seconds, repeating every five seconds until the
driver leaves the pad or exits the vehicle.
While a player pilots an airborne starship with navigation lights off, the host
warns them and fines them 500 credits after five seconds, then every five
seconds until they switch the lights on or land. The timer resets when the
violation ends or the pilot changes; unoccupied ships and scheduled shuttles
are not fined. These fines can occur alongside unauthorized landing fines.
Shuttleport landing lights flash continuously, turning red whenever a player
vehicle or starship is on or above the pad; otherwise they flash white. Each
square shuttleport tile is five meters wider than the shuttle's length.

The day/night cycle lasts ten real minutes: five minutes of day followed by
five minutes of night. Sunrise and sunset each fade over 30 seconds.

The sample scene contains a bike, Airspeeder and large droid made from unit cubes.
Dimensions are width x height x length (X x Y x Z): 1 x 1 x 4, 1 x 3 x 5
and 5 x 15 x 5.
Orange engine cubes and blue power cubes are scattered around the terrain.
For prototype testing, the vending machine beside the crafting terminal
dispenses unlimited free, fully charged power cubes. Select the machine,
click it again within the action circle, and choose Free Power Cube. Each
action adds one cube to your inventory; an available slot or stack is required.
Choose Rechargeable at the same machine for a rechargeable power cube.

Blue 15 x 25 m vehicle recharge tiles are southeast of the starting area and at
the starport. Delivery missions also provide 15 x 25 m recharge tiles; each has
5 m clearance on every side of an aligned HM-77. Select and click the adjacent
Vehicle Garage Terminal to spawn a shared vehicle; clear the center of the tile
first. New powered vehicles start with an engine cube and a
fully charged rechargeable power cube in every power slot. The unpowered HM-77
has no accessible engine or power slots and receives no cubes.
Vehicles are saved by the host alongside the original scene vehicles; restored
vehicles keep their saved power slots. Installed rechargeable cubes charge from empty to full in two minutes
while the stationary vehicle's entire footprint is over the tile at ground/hover height.
Garage, delivery and starport charging pauses during movement or turning and
resumes after the vehicle has been still for a quarter of a second.
Starships cannot charge at vehicle garages or delivery recharge tiles.
They charge even while the vehicle is on; the garage supplies their operating
power while they charge. Regular power cubes do not recharge. Charge state and
cube type persist through transfers and host saves.

The glowing green 50 x 20 repair garage tile is southwest of the starting area.
Vehicles on it are repaired at the same rate as rechargeable cubes charge:
100% of maximum chassis integrity over two minutes. Repairs work while the
vehicle is powered on or off, and repaired integrity is saved by the host.

Left-click a cube to select it, then left-click it again within the capsule's
action circle and choose Pick up. Select and click a vehicle the same way, then
choose Inventory. Select a player item, then click a vehicle slot to transfer
one item. Click a filled vehicle slot with no player item selected to take one.
The bike has 4 cargo slots, the Airspeeder has 16 and the large droid has 24, in
addition to one engine slot and one power slot each.

Enter an unoccupied vehicle whether it is on or off, even with empty cube
slots. To drive it, install one matching cube in each dedicated slot and turn
it on from its menu or press T while riding. WASD drives when it is on; E
dismounts. The vehicle remains on and hovering until switched off, a required cube is
removed, or the power cube runs out of energy. The energy bar above the vehicle
shows its remaining charge. Vehicle energy or cargo capacity and chassis bars
are shown only while you select or ride that vehicle, or its connected
HT-77/HM-77 partner. Energy drains slowly
while powered on, even when
parked, and drains faster with distance driven. An empty cube remains installed
but cannot power the vehicle; replace it with a charged cube. A full cube lasts
about 33 minutes at idle; driving uses an additional 0.005% per meter.
Press T or use its menu to switch power while riding. Dismount before accessing
the vehicle inventory.
Use Turn lights on/off in the vehicle menu while outside or riding. Press L
while riding to toggle the forward headlights, even when the vehicle is off.
Each cube projects a beam up to 100 meters and other players see the same state.
Headlights remain in their current state when you dismount, but
reset when the vehicle is loaded again. On foot, L controls the player light.
All player starships have flashing white navigation lights, controlled from the
vehicle menu or the rider controls independently of ship power.
Use the HT-77 Heavy Transport vehicle menu to toggle its flashing amber warning lights. Lamps
are mounted at the rear, top, and sides of both the HT-77 and HM-77. The HM-77
warning lights flash only while it is connected to an HT-77 with warning lights
enabled. They flash twice in quick succession, then pause for one second. Each
lit warning lamp casts an orange glow with a two-meter range.
While hovering, vehicles gently sway and cast a blue glow onto the ground.
The glow and sway fade as the vehicle powers on or off.
Powered vehicles also kick up fast-moving cube dust beneath and around them;
the cubes grow and fade as they disperse.
The dust is visual only, appears for each client, and stops when power is lost.
Vehicle and starship engines produce spatial sounds with different tones for
different sizes. They spool up when powered on and wind down when switched off
or power is lost; nearby players hear them too. After landing, each engine
releases a spatial steam hiss once, independently, 2–5 seconds later, whether
the engine is on or off. The unpowered HM-77 has no engine or steam sounds.
While a powered starship ascends, its thruster flames are accompanied by a
separate spatial roar that fades when the flames stop.
Above 50 meters over the terrain, starship ascent flames turn blue; they return
to orange and red at or below that height.
Thruster particles glow and cast matching light on nearby surfaces while powered.
Starships make a spatial thud on touchdown, whether powered on or off. Ground
vehicles and the towed barge thud when their hover settles onto the ground.
Starship engine, steam, thruster and touchdown sounds fade over a maximum range
of 500 meters; ground vehicle sounds fade over 35 meters.

The HM-77 Freight Barge is a black 5 x 5 x 15 unpowered trailer with 32 cargo
slots and a maximum of 1,000 items across all stacks. Incompatible or
unstackable items can fill the slots before reaching that limit. Existing
over-capacity cargo remains available for removal, but no items can be added
until the total is below 1,000. Its front hitch connects automatically to the
rear of the HT-77 when the hitches are close and both vehicles face
approximately the same direction.
HM-77 cargo stacks hold up to 250 items; player inventories and other vehicles
retain their 99-item stack limit. Transfers still move one item at a time.
Hold Left Shift with a movement key to reverse the HT-77 toward the barge.
The barge follows and pivots behind the HT-77, hovering while it is powered on.
Select the HT-77 and choose Disconnect barge to release it; move away before
reconnecting. Select the barge to access its cargo. The host saves its cargo
and position; hitch links are rebuilt from proximity after a restart.
Each item adds one mass unit to the HM-77's 375-unit empty mass. While attached,
the HT-77's speed and acceleration are divided by 1 plus the barge's total mass
divided by 1,000, and its energy consumption is multiplied by the same factor.
An empty barge therefore gives about 73% speed; a full barge gives about 42%.
Removing cargo or disconnecting the barge immediately reduces the towing load.

Glowing street-light cubes appear in Play mode around the starting area, the
large building, each Northern Town building, the garage buildings and the
garage terminal. They hover 10 meters above the ground and shine downward.

The host saves vehicle position, direction, power state, dedicated slots and
cargo in its existing host-inventory.json. Cube energy follows the cube through
inventory, cargo, and dropped pickups. Energy is saved at least every five
seconds while in use and when switching power or transferring a cube. A transfer saves the player and
vehicle inventories together. Vehicle state is local to the host, not cloud
storage.

Resource surveying and crafting test
-------------------------------------
Resource hotspots are generated from a UTC daily seed when the scene loads and
shift when the scene is loaded on a later UTC day. Press V to survey the nearest
hotspot; the result shows concentration, Overall
Quality (OQ), and Conductivity (CD). Pick up the resource cubes at the hotspot
to gather stacks with those OQ and CD values.

Select and click the crafting terminal within the action circle. Choose Engine
Cube and select at least 5 metal and 3 petrochemical resources, or choose Power
Cube and select at least 5 metal and 3 energy resources. Then choose Assemble.

Assembly has a 90% success chance. Failure consumes the selected resources.
A successful prototype has five experimentation points. Select it in the
terminal and use Experiment: each point has a 75% chance to increase speed by
4 percentage points, otherwise speed decreases by 5. Finish creates an Engine
Cube; unused points are lost. Its speed percentage multiplies the normal
vehicle speed when installed. Engine speed is derived from weighted resource
OQ and CD. Power Cubes are crafted directly; their OQ is retained when
installed. Pre-existing engine cubes retain normal speed. The host saves
prototypes, crafted stats, and installed engine and power quality. Resource
pickup IDs include the UTC date, so gathered deposits reset when the map shifts.

In the player inventory, left-click a slot to select it and left-click the
selected slot again to open its item actions.
