Combat prototype

Host or join a session, then click the red capsule near the starting area.
Press 1-5 or click an action to fire. The green circle shows the 10m pistol
range; shots also require an unobstructed line of sight. Dismount first.

1 Quick Shot: Health damage, no HAM cost.
2 Power Shot: greater Health damage.
3 Crippling Shot: Action damage.
4 Disrupting Shot: Mind damage.
5 Burst Fire: damage to all three pools.

The action bar displays Action and Mind costs and the shared cooldown applied
after each action. It is hidden while riding a vehicle or aboard a shuttle,
and reappears when you leave. Those pools regenerate at 4 points per second while all
three player pools are above zero. HAM damage adds wounds equal to 10% of
damage to the affected pool, reducing its maximum until treated at a medical
terminal. Wounds are capped so each pool retains at least one point of capacity.
All HAM damage also adds battle fatigue at half the total damage amount, up to
100. Fatigue reduces all healing by up to 50% and recovers at 1 point per second
after combat ends. Player wounds and fatigue persist in the host character save;
NPC wounds and fatigue are networked and reset on respawn. The server validates
and applies attacks.
Your compact Health, Action and Mind bars are in the top-left corner. Press H
to hide or show your overhead HAM bars; the compact display stays visible.
Successful hits produce a brief spark burst on the side of the dummy facing
the attacker; the effect is shown to all players in the session.
The stationary dummy is defeated when any one pool reaches zero and returns
after eight seconds; its state is shared with the session.

This is a fixed-ability training prototype, not a complete combat system:
there are no weapons or skill requirements, combat queue, enemy attacks,
entertainer fatigue treatment, death, or player incapacitation handling yet.

Vehicles can also be selected and attacked on foot. Each action deals the sum
of its HAM damage to chassis integrity. Damage is server-authoritative and
saved, and future NPC attacks can call Vehicle.ApplyDamage on the server.
Smoke increases as integrity falls, with occasional sparks that briefly light
nearby objects; at or below 5% the vehicle explodes,
safely dismounting its rider and destroying its installed cubes and cargo.
Destroyed vehicles stay destroyed across host restarts. Collectible world
pickups display a full integrity bar but cannot currently be damaged.

Maximum chassis integrity: bike and M-68 400, Airspeeder 600, HT-77 Heavy Transport and
HM-77 1000, M86 Landspeeder 1500, Scout Speeder 350, Cargo Hauler 800.
