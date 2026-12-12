using UnityEngine;

namespace FPSBase.Core
{
    /// <summary>
    /// The dev blog (main menu) and the "what to test" checklist shown on the left of the screen. Update both with
    /// every build: bump <see cref="TestListVersion"/> when the checklist changes so the ticks start fresh.
    /// </summary>
    public static class DevNotes
    {
        public struct Post { public string date, title, body; }

        /// <summary>Newest first.</summary>
        public static readonly Post[] Blog =
        {
            new Post { date = "Update 129  ·  Dec 12, 2026", title = "Smoother frames, no more poles of dirt when dozing, and each excavator track on its own trigger",
                body =
                "• Smoother with a big worked map and lots of machines. The dug ground's redraw is now shared across your processor's cores, the settling dirt no longer goes through its whole waiting list every frame to move a few squares, playing alone skips the bookkeeping only friends need, finding which piece of ground a rock or a bucket is on is instant instead of a search through 140 pieces, the loose rocks do much less work, and the river never makes a frame wait for its water. On a copy of your save, timed the same way before and after: walking about 15 ms a frame down to 11, digging 35 to 31, driving the pickup 13 to 11." + "\n" +
                "• Fixed: thin poles of dirt metres tall, with clods riding up them, when dozing dirt over an edge (the 66.5 t at a river bank). Squares standing up steep now settle first instead of waiting behind thousands that had a centimetre to go: the worst spike while dozing in the test went from about 1.3 m to under half a metre." + "\n" +
                "• Excavator controller, new default: the left and right triggers drive the left and right tracks forward, the left and right bumpers drive them back (both triggers: straight ahead; one: pivot; one trigger and the other bumper: spin on the spot). The thumb (and a front blade) is on the D-pad's left and right. You can change them in Controls." + "\n" +
                "• Digging into a creek's bank no longer caves the bank in far back from the bucket: the land's own slopes stand, and only what your digging makes steeper falls in, less and less further back." + "\n" +
                "• Dozers and other machines no longer roll back down a hill when they stall climbing it (they hold where they are; only a slope steeper than about 40 degrees still slides)." + "\n" +
                "• Fixed: a dozer parked beside freshly pushed dirt could end up stuck \"buried\" and unable to drive out." },
            new Post { date = "Update 128  ·  Dec 11, 2026", title = "Sharper jetboat turns, a sticky charge, two seats and smoother play",
                body =
                "• The jetboat turns much more sharply at speed: flat out, hard over on the wheel swings it round about three times as fast as before (around 55 degrees in a second at 55 km/h), leaning into the turn. It still needs throttle to turn." + "\n" +
                "• Sticky charge: buy them at the equipment dealer (left side of the shop). Y takes one out; aim and hold R (or the left mouse button) and let go to throw. It sticks where it lands, beeps for four seconds and blasts the grey stone into loose rocks you can push with a dozer or grab with a bucket or thumb. Stand well back. Crown land can't be blasted. Works with friends and is saved." + "\n" +
                "• The pickups, dump trucks and semis have a passenger seat: get in it from the look-at menu. A friend driving sees you sitting there. Works in VR." + "\n" +
                "• Smoother with lots of machines: machines left parked go to sleep, and their rams, arms and tracks skip work when nothing's moving, so a yard of dozers and excavators costs much less. Hosting a friend no longer makes a pile of throwaway memory every frame sending your dug ground, so the short freezes while it's cleared happen about half as often. Clods are sent and drawn with less work." + "\n" +
                "• Fixed: spikes of dirt standing up while dozing with the big dozer. The dirt that had to slide down was queued behind the fresh dirt the blade kept pushing and never got its turn; now it does, and the piles settle flat behind you." + "\n" +
                "• Dirt in a truck bed settles into a mound of clods and stays put when you drive off and brake, instead of floating in a column." + "\n" +
                "• Map pings now show in the world as a tall yellow see-through column, so you can just look around and spot them." + "\n" +
                "• Roads swing round onto bridges over the last 20 metres instead of turning in one sharp corner (that folded the dirt road over itself). Dozing on land you don't own, or on public roads, no longer lays your lot road's blue lines." + "\n" +
                "• The dump marker in third person on the excavator shows where the load really comes down." + "\n" +
                "• Fixed: a single-player world and a multiplayer world with the same name shared one save file, so saving one put the other aside. Each now keeps its own file." + "\n" +
                "• The what-to-test list is off by default (turn it on in Options)." },
            new Post { date = "Update 128  ·  Dec 10, 2026", title = "Repositioning a truck and trailer on a hill works",
                body =
                "• Fixed: Reposition (or a tow) on a hill could leave the pickup's trailer stuck: the truck was set down dead level, so on a slope its nose or tail was in the ground, and the trailer was only tipped up and down behind it, never side to side, so on a side slope one side's wheels were in the hill. Facing up a steep hill the trailer couldn't tip down far enough and was left with its wheels in the air." + "\n" +
                "• Now the truck is set down lying along the ground, and the trailer is tipped and rolled to the ground behind it so every wheel meets the ground and nothing else of it is in it. On bumpy country ground it looks for the nearest spot where the whole rig fits, instead of leaving the trailer hung up on a hump." + "\n" +
                "• Checked on hillsides up to 24 degrees with the ground rising behind the truck, falling away behind it, across it and at a slant, and on rolling ground, with the tilt-deck, the fuel bowser and the gooseneck: each time the trailer was set down on its wheels and rolled along behind the truck (or ahead of it backing down, facing up a steep hill). Not fixed yet: on the roughest bumps the pickup itself can be set down in a hollow it can't climb out of, trailer or no trailer." },
            new Post { date = "Update 127  ·  Dec 10, 2026", title = "Jetboats in multiplayer, wakes, and a bow rope for launching and loading",
                body =
                "• The jetboat in multiplayer: a friend sees your boat float where it is on your game, sees it go when you drive it (its nozzle turning, its wake behind it), and sees it tied, winched on, strapped down and floated off as you do it. Either of you can tie or untie a friend's boat from a trailer." + "\n" +
                "• Wakes: a moving jetboat leaves two waves running off its stern in a vee with a white wash down the middle, biggest just before it gets on the plane, drifting off with the current and dying away. They're real waves: crossing one (a friend's, or your own turning back) lifts and rocks the boat. Spray comes off the jet and the bow." + "\n" +
                "• Launching: back the trailer into the river and once the water's deep enough, the boat floats up off its bunks by itself and drifts back on a short yellow bow rope tied to the winch post. The rope floats on the water and swings with the current. Untie it from the trailer's menu and the boat's free." + "\n" +
                "• Loading: bring the boat up behind the backed-in trailer, get out and tie its bow rope on from the trailer's menu. The winch takes the slack in and draws it over the bunks; pull the trailer out of the water and the boat settles onto the bunks (they centre it), rides up to the bow stop and is strapped down." + "\n" +
                "• Fixed: launching off a trailer backed down a steep bank could drop the boat through the map. The boat can't end up in the ground any more: if its hull's caught in the bank it's lifted out." + "\n" +
                "• Your lot road's blue lines are drawn once per road: driving the blade over road that's already there lays no more, and old saves' repeated passes are drawn once." },
            new Post { date = "Update 126  ·  Dec 10, 2026", title = "Jetboats on the rivers, and a trailer to haul them",
                body =
                "• New in the dealer's Transport & fuel: the Jetboat 5.7 m ($52,000). A welded-aluminium river jetboat: red topsides with a white stripe, two consoles with wrap windscreens, gauges, a GPS screen and a wheel that turns, bucket seats, a rear bench, the engine box, bow rail, nav lights, and the jet out the back with a nozzle that swings as you steer and a reverse bucket that drops when you back up." + "\n" +
                "• It really floats on the rivers' water: it sits about 25 cm deep, rocks and leans, gets on the plane at speed (about 60 km/h top) and the current carries it. Steer with the jet (it needs throttle to turn), S drops the reverse bucket. Left with nobody in it, it's tied off where it is." + "\n" +
                "• The Jetboat Trailer ($6,500): galvanised single-axle trailer with carpeted bunks, keel rollers, guide-ons, fenders, lights and a winch post with a bow stop. Tow it with the pickup's pintle hook. Back it into the river and from its menu winch the boat on (it's pulled up to the bow stop and strapped down) or launch it off the back. A boat parked right behind it on dry ground can be winched on too." },
            new Post { date = "Update 125  ·  Dec 10, 2026", title = "Friends' games stop rebuilding ground you dug far away",
                body =
                "• Multiplayer: when the host digs far out in the country, that ground now stays loaded on a friend's game for a minute after the last change (was 15 s), so it isn't dropped and rebuilt with a stutter while the dirt is still settling." },
            new Post { date = "Update 124  ·  Dec 9, 2026", title = "Big dozer pushes run smoother",
                body =
                "• A 22 t dozer pushing a big pile (about 4,400 clods) now runs about 63 fps instead of 55, and its worst stutters dropped from up to 39 ms to about 24 ms." + "\n" +
                "• Clods now bump into each other on another CPU core, so the game doesn't wait for it, and each clod looks up the ground once a frame instead of five times." + "\n" +
                "• The dozer weighs the dirt ahead of its blade once a frame instead of twice." + "\n" +
                "• Dirt settling is cheaper: each square of ground settles about 2.8x quicker to work out, and sinking clods land in batches." },
            new Post { date = "Update 123  ·  Dec 9, 2026", title = "Dirt rolls over the blade like a wave; the ground near you keeps up",
                body =
                "• Dozing: the dirt you cut now rides up the blade's face, curls over the top and falls in front of it, pushed up by the dirt coming up behind it, over and over like a wave (it used to mostly slide along the bottom)." + "\n" +
                "• The ground near you is redrawn at once: dirt settling or landing within 14 m (a bucket's spill, clods coming to rest, a wall slumping in) waited up to a third of a second to show. Now about 0.02 s." + "\n" +
                "• Spreading dirt with the bucket: what its back and sides scrape turns into clods again (it was moved as plain ground since the clods were cut back on Nov 28)." + "\n" +
                "• More clods allowed now they're quicker: a dozer can have 4500 out (was 3000), 9000 in all (was 7000)." },
            new Post { date = "Update 122  ·  Dec 8, 2026", title = "Dozers push a full blade at full speed; your lot roads are blue lines",
                body =
                "• Dozers: the 'dirt in front of the blade' bar is gone. Each clod in front of the blade now counts its own weight (gravel and clay are heavier than topsoil and sand), and a dozer pushes freely up to a limit before it slows: about 1.6 full blades (small dozer 5.6 t, 22 t 14 t, 66.5 t 47 t). A full blade now goes at full speed (it went at about half before). Past the limit it slows hard and struggles (about 4-5 km/h at well over it). The machine's info panel says how many tonnes you're pushing." + "\n" +
                "• The road your blade lays on your own lot was a row of flat brown slabs at the ground's first height: dug or piled on, they stood in the air or got buried, and nothing ever took them away. It's now a blue line along each edge of the road, lying on the ground as it is and redrawn as the ground changes. It still counts as a road for the lot's value." },
            new Post { date = "Update 121  ·  Dec 8, 2026", title = "Dozers push more and stop sticking; dug roads; truck loads stay in",
                body =
                "• Dozers: the blade cut only 94% of the width you see, so its ends left a ridge. It now cuts out to its drawn ends. The tracks grip 15% better." + "\n" +
                "• Dozers stuck backing up: a full blade's heap kept holding the machine back even with the lever pulled into reverse. Backing away from it now goes straight off." + "\n" +
                "• Dirt settling out of the heap in front of the blade no longer spreads back under the tracks (it made you ride up and cut crooked). It goes in front of the blade, and the heap spreads half as wide, so it stays a heap. A full blade is now about 40% more dirt and goes at about the same speed as before." + "\n" +
                "• No more flying off: ground changing under a machine could kick it out at many times its top speed for 20 m. On its tracks or wheels it now goes no faster than it drives." + "\n" +
                "• Dirt roads can be dug. Where you dig, fill or pile on one, the old dirt strip goes and a blue line along each edge shows where the road runs (still a road on the map and for the drivers). Level it back and the strip comes back." + "\n" +
                "• Truck loads: a long truck driving off with a load of grains let go of them only when its back end was already past the edge of where the loose dirt is worked, and the grains there fell out (a 25 t lost 40% in 30 m in the test, now none). A load put back in a box fills it in even layers, not all in its lowest corner." + "\n" +
                "• You standing on the ground when a piece of the country is made no longer makes the ground under you undiggable." },
            new Post { date = "Update 120  ·  Dec 8, 2026", title = "Smoother digging, dozing and driving; friends join without freezing",
                body =
                "• Frame rate (measured on a real save, Ultra 1080p): driving the pickup went from about 35 to 55-62 fps, digging with the 20 t from 38 to about 47 over a long dig, dozing stays about 47. The loose dirt left behind no longer keeps working while you drive away, and less is drawn in the distance (far flat ground casts no shadows it can't show, tiny far-off town bits aren't drawn)." + "\n" +
                "• Dozer freezes of up to a second are gone: when a big heap in front of the blade sank in all at once, each clod spread its dirt on its own. They now go in patches (the longest frame in four minutes of dozing went from 1 second to 0.06)." + "\n" +
                "• A stutter every second and a half while digging is gone (the loose dirt searched everything in the world for truck beds)." + "\n" +
                "• A friend joining your world: their screen froze for 15-30 seconds while their game built your map in one go. Now they get a loading screen with a moving bar, and the game stays live." + "\n" +
                "• The dump marker over a truck shows where the bucket's load really comes down again (it was landing up to three quarters of a metre past it, over the far side)." + "\n" +
                "• Still to do: dips into the low 20s remain while dozing or digging hard (thousands of clods moving at once)." },
            new Post { date = "Update 119  ·  Dec 8, 2026", title = "Spinning tyres grip on dirt",
                body =
                "• A truck stuck with its wheels spinning in dug dirt pushed with only half its grip: a spinning tyre lost its bite as it would on a road. On dirt it now digs in and keeps nearly all of it (on a road it still loses its bite)." + "\n" +
                "• Repositioning a truck: it's set down on the ground it's on, not on dirt far below it." },
            new Post { date = "Update 118  ·  Dec 8, 2026", title = "Trucks climb out of shallow ditches",
                body =
                "• Trucks stuck spinning all their wheels at the lip of a shallow ditch: a spinning tyre now grips the lip of dug dirt and rolls up over it (the 25 t haul truck climbs a 0.5 m lip in about 2 seconds, loaded or empty). Walls, and anything taller than the tyre's axle, still stop them." },
            new Post { date = "Update 117  ·  Dec 7, 2026", title = "Dozers: no spikes, the ground keeps up, no more stuck on nothing",
                body =
                "• Dozers making pass after pass into a hill: the dirt stood up in spikes. Fifty or sixty clods sinking into the heap in front of the blade at the same moment all went into one small square, 3.5 to 4.5 m of dirt at once. Now once a spot has had a quarter of a metre, the rest spread out round it (in the test the tallest spike went from about 1.1 m to under 0.3 m)." + "\n" +
                "• The ground not updating: the piece of ground nearest you is redrawn first, and while you push dirt it changes every frame, so below about 33 frames a second the piece beside it could wait 3 seconds or more, a step or a spike where the two met. Now a piece that's waited comes first (under a second in the test, usually the next frame)." + "\n" +
                "• Dozers stuck on nothing: up on their own spoil heap or nosed down into a dip, the tracks' grip went on holding the machine there, and it could go neither up nor down. Now it drives off downhill with gravity helping (a heap of loose dirt steeper than about 30 degrees is still too steep to climb, as for a real dozer). And dirt slumping right beside you now changes the ground the machine drives on straight away: it could stand as an unseen bump for a moment." + "\n" +
                "• Excavator buckets: curling in and out, the dirt heaped over the back wall rolled out the back. The back now stands up to the hinge as a real bucket's does (the 20 t lost about 0.1 m3 out the back in a test, now none)." + "\n" +
                "• Clean-up bucket: the ground no longer moves about behind it without turning into clods, and cleaning the bottom of a trench it digs down instead of the ground caving in behind it." + "\n" +
                "• A loaded truck driven away no longer turns into a smaller striped heap: the load keeps its clods." },
            new Post { date = "Update 116  ·  Dec 7, 2026", title = "Excavator buckets fill right up, nothing dumped behind them",
                body =
                "• Excavator buckets were counted full at about two thirds of the way: a bucket showed 114% with the dirt not even level in it. Every bit of dirt counted as more room than it takes up. Now a bucket is full when it's really full, and the panel shows how full its room is (and how much dirt is in it)." + "\n" +
                "• Because it thought it was full, the bucket dropped what it went on cutting behind it, which piled up and stood in spikes (4.6 m3 in one pull of the 20 t's stick). Now nothing is dropped behind a bucket that isn't full, and the 20 t's bucket comes up fuller (about four fifths of its room in a test pull, was three fifths)." },
            new Post { date = "Update 115  ·  Dec 7, 2026", title = "No more dirt piling up behind the bucket",
                body =
                "• Excavators at low dig resistance: a full bucket dragged on no longer keeps cutting and dumping what won't fit behind it. In one test dig the 20 t dropped about ten bucketfuls in one spot behind its bucket, which piled up and stood up in spikes; now it's under two, spread across the bucket's width." + "\n" +
                "• The machine still stays down on its tracks digging at 0%." },
            new Post { date = "Update 114  ·  Dec 7, 2026", title = "The main menu's machines work properly",
                body =
                "• The main menu: the excavator behind it no longer stands itself up on its tracks or gets shoved about. It eases its bucket in, the dozer pushes its pile up in front of it instead of into it, and every load lands in the truck, which fills up and tips." + "\n" +
                "• Excavators at low dig resistance: the back of the bucket no longer shaves so much ground aside, so more of what you cut goes in the bucket." + "\n" +
                "• Multiplayer: on a busy link, a friend's bucket emptying shows on everyone's game straight away; it could look full for seconds after the dump." },
            new Post { date = "Update 113  ·  Dec 7, 2026", title = "Excavators stay down, no dirt spikes for friends, a cleaner screen",
                body =
                "• A cleaner screen: the DIGGING TOO HARD bar at the bottom is gone, and so is the list of keys at the top left (they're in Help, F1, and the key bindings). The FPS counter, if you have it on, is now at the top left." + "\n" +
                "• The machine panel at the bottom left is more see-through, with a slider for it in Options, Game, under Labels: Machine panel opacity." + "\n" +
                "• The job labels over the houses are more see-through and get smaller the further away they are." + "\n" +
                "• Excavators: with the dig resistance turned down, digging hard no longer lifts the machine off its tracks (at 0% the 5, 20 and 50 tonne rose 0.2 to 0.6 m, now 0.1 m at most). The ground gives under the bucket and its teeth instead. A full bucket also keeps cutting while you curl. Pressing down on the bucket's bottom with just the boom still lifts the machine, like a real one." + "\n" +
                "• Multiplayer: friends who aren't hosting no longer see dirt spikes when someone dozes. A caved-in wall was left standing when two players had last touched the ground under it, and a friend's game could take older ground in among newer." },
            new Post { date = "Update 112  ·  Dec 6, 2026", title = "Clods roll, a full blade keeps going",
                body =
                "• The clods in front of a dozer blade roll instead of shaking. In a heap the blade squeezes, every clod pushed its neighbours fully apart every frame, into the next ones, which pushed it back: they jumped 3 to 5 cm a frame. Now they ease apart over a few frames. In the test the shake went from 30-55 mm a frame to 5-12." + "\n" +
                "• A dozer pushing a full blade keeps more of its speed. The heap dragged on the ground as if it were grinding, not sliding: the medium dozer went 4.8 km/h with a full blade, now 6.3; the mining dozer 4.5, now 6.0; the small one 4.1, now 5.3." },
            new Post { date = "Update 111  ·  Dec 6, 2026", title = "Three players see the same dirt",
                body =
                "• Three-player games stay in step. On a busy link the dirt drifted apart between players: a friend's bucket looked full when it wasn't, ground by a caving trench was metres different on each screen, and some of it stayed wrong for good. In a test copying Steam's send rate for each friend, a friend's bucket showed twice the dirt it held and the ground was off by up to 3.7 m. With this update both match." + "\n" +
                "• A tall wall caving in now caves on one game only (whoever dug there last) and the others get the result. Before, every game caved the wall its own way, so the dirt went different on each screen and the flood of messages choked the link." + "\n" +
                "• The ground repairs itself: every few seconds the host and each friend compare their ground square by square, and any square that's different is put back to the host's." + "\n" +
                "• Who's driving, and a newly bought or delivered machine, now go ahead of the dirt, so a new dozer shows up for your friends even in the middle of heavy digging. A friend who joins late sees the others' machines moving, with what's in their buckets, not frozen where they were." + "\n" +
                "• Friends no longer see a river going straight up into the sky. Water from a friend's game was drawn on ground your game hadn't made yet, which read as 10 km up." + "\n" +
                "• Pressing the use key on a machine now leaves a note in the game's log (what was picked, and what had the screen), to chase the tow menu needing a few tries on some friends' games. Everyone needs this update to play together." },
            new Post { date = "Update 110  ·  Dec 6, 2026", title = "No dirt spikes, machines don't beach",
                body =
                "• No more spikes of dirt by the mountains. The countryside is dug in 28 m squares, and each square leaves its thin edge for the next square to settle. At the edge of the map there's no next square, so dirt you pushed up against the mountains stood up in tall spikes that never slid down. Now a square settles its own edge when nothing is next to it." + "\n" +
                "• Bulldozers, loaders and graders don't get stuck on their bellies. Their bodies gripped the dirt like rubber, so a belly or frame resting on a ridge held the machine back as hard as the tracks pushed: it stopped, lurched forward, stopped again. They're steel now and slide over dirt. The tracks and tyres grip as before." },
            new Post { date = "Update 109  ·  Dec 6, 2026", title = "Flight sticks",
                body =
                "• Flight sticks. One or two joysticks (Thrustmaster, Logitech and the like) now work as they are, next to the keyboard and an Xbox or PlayStation controller. In an excavator the left stick swings and runs the stick, and the right stick works the boom and bucket, like a real excavator's joysticks. The left hat drives the tracks and the right hat the front blade. In trucks, dozers and loaders the left stick drives and the right stick works the blade or arms." + "\n" +
                "• Settings > Controls > Change key bindings has a new Sticks column. Click it, then move an axis, press a button or push the hat to bind it. It says which stick is Stick 1 and Stick 2, with a button to swap them if they came up the wrong way round. While you're using a stick, the hints in the bottom left name its inputs (S1 fwd, S2 hat up...)." },
            new Post { date = "Update 108  ·  Dec 5, 2026", title = "Excavators in a hole aren't buried",
                body =
                "• An excavator that has dug itself down into a hole no longer says it's buried when it isn't. To tell, the game looked at the ground just outside the machine all round, and it took the machine to reach as far as its boom, stick and bucket do. So it looked metres out past the tracks, up on the dirt piles, and saw dirt above the tracks on every side. Now it looks just round the tracks and house. The loaders' arms are left out the same way." + "\n" +
                "• The tow truck takes anything Reposition can: a machine sunk part way into dirt can be towed out. Before, the tow wouldn't come for a machine with any dirt banked round it." },
            new Post { date = "Update 107  ·  Dec 5, 2026", title = "The 100 t excavator retired",
                body =
                "• The 100 t mining excavator is no longer sold at the dealer, in any paint. One you already own stays in your save and still works." + "\n" +
                "• The stick and curl resistance sliders work. They only changed how much power the cut asked for, and a real bite asked for far more than the pump has at any setting, so the arm went the same slow speed whatever you set. Now 0% means the dirt hardly slows that ram and 200% slows it twice as hard. In the test, the curl went 56 degrees in its first second through the dirt at 0%, 15 at 100% and 6 at 200%. The stick went 7.7, 5.2 and 2.7. 100% digs exactly as before." },
            new Post { date = "Update 106  ·  Dec 5, 2026", title = "Steady excavators, dozers that push through and dirt cut at the edge",
                body =
                "• Excavators: pushing the boom down into the ground no longer makes the machine jiggle and shake, even with the dig resistance turned low. The bucket's grip on the ground braked harder than the machine could take and threw it back and forth 50 times a second." + "\n" +
                "• Excavators: the dirt you cut comes loose at the cutting edge, where it was cut, and the bucket scoops it in. Before, it appeared about a metre inside the bucket. The clean-up bucket too. Buckets fill as much as before." + "\n" +
                "• No clod goes through the floor, sides or back of any excavator bucket in the tests, and none is left stuck in the steel after digging or tipping. A few on the 100 t can still be drawn slipping past the front corners for a frame when the game runs slowly." + "\n" +
                "• Dozers: \"Dirt in front of the blade\" counts only the dirt ahead of the blade and above its edge. It counted dirt beside and under the machine too, so it read full on top of a mound." + "\n" +
                "• Dozers: after pushing a big pile, lift the blade and drive forward and it goes straight away. It used to stay stuck until you backed up." + "\n" +
                "• Dozers: the clods rolling in front of the blade flow instead of vibrating, and pushing a big pile is much easier on the frame rate (the medium dozer's dirt took 12.7 ms a frame, now 2.4 to 4.5)." + "\n" +
                "• The map: click a lot's dot to open it on your phone's Property page, with its Buy button." + "\n" +
                "• VR: each eye's picture starts at a size a laptop's graphics card can draw. SteamVR asked for nine times a 1080p screen's pixels for a Quest 3, which ran at about 3 frames a second." },
            new Post { date = "Update 105  ·  Dec 4, 2026", title = "A 360 view for the excavators",
                body =
                "• A new loading screen, in the menus' colours: the title, what it's doing, and a bar that fills as it goes, with how far along it is and how long it's taken. The land is now made a piece at a time, so the bar keeps moving while a big map is built instead of the screen standing still." + "\n" +
                "• The map (M) is redone. The map fills the left of the window, with travel and your machines on the right, all on one screen. Every machine has Tow to me, Tow... and Flip on its own row, and when you tow something the cost and the Tow it there button sit beside the map. No more scrolling." + "\n" +
                "• Your arrow on the map and the minimap points the way your vehicle faces while you drive, not the way you're looking." + "\n" +
                "• The map is twice as sharp, and the machines and trailers on it are pictures of the real machines from above, in their own paint." + "\n" +
                "• Land on the map is now a small dot: red for sale, grey if someone else bought it. Point at one to see its price, the price per acre, its size, the ground, and whether it has highway, creek, road or power." + "\n" +
                "• Click a lot's dot on the map to open it on the phone's Property page, with its picture, what's for it and against it, and the Buy button." + "\n" +
                "• Right-click the map to ping a spot. Your friends see it on their map, minimap and compass with your name, and get a line in chat. Right-click it again to clear it, or it goes by itself after 5 minutes." + "\n" +
                "• Your own land shows on the compass at the top." + "\n" +
                "• Flat fields on the map no longer have a maze of contour lines over them." + "\n" +
                "• Excavators have a 360 view on the cab screen, like the new trucks: the machine from straight above with the ground all round it, on the left of the screen beside the rear camera. The picture turns with the cab, so the cab always points up it, and the machine fills most of it. Switch it off on the screen's Mode page (\"360 view\")." + "\n" +
                "• The dirt in the 20 t, 50 t and 100 t buckets stays in the bucket as you see it. Clods were drawn running on ahead of the bucket, through its floor and side plates, and clods lying under the ground beside the bucket were popped up through its back into it. Now the steel holds them, a clod sits still in the load while you swing, and clods on the ground the bucket swings over stay where they lie." + "\n" +
                "• VR (early): there's a new \"Play in a VR headset\" switch on the pause menu's options, for a Quest 3 on Quest Link, Air Link or Steam Link. It starts in the headset from the next time you start the game. In a cab, squeeze a grip on a joystick, lever or the wheel to take hold of it, and the thumbsticks work the machine too. It hasn't been tried in a real headset yet. Off (as it starts), the game is the same as before." },
            new Post { date = "Update 104  ·  Dec 3, 2026", title = "Friends see your chain and your blade",
                body =
                "• Multiplayer: your friends now see your excavator's lifting chain. Let it down and it hangs and swings from the bucket on their screen, as long as yours; stow it and it reels up. Before, they only saw it with a block hanging on it." + "\n" +
                "• Multiplayer: your friends see your excavator's front blade go up and down. On the machines with a thumb (the 20 t and bigger), only the thumb was being sent, so the blade never moved on their screen." + "\n" +
                "• The blade on those machines is saved where you left it too." + "\n" +
                "• A friend's truck or machine is no longer heard from right across the map. Every engine played a fifth of its sound straight in your ears wherever you stood. Now a machine's sound comes wholly from where it is and fades to nothing about 90 m off, except the one you're sitting in." + "\n" +
                "• New sliders for how hard the dirt holds back the excavator (pause menu, Game tab, and the cab screen): swing, boom, stick and bucket curl, each from 0% (the dirt doesn't slow it) to 200%. 100% is as before." + "\n" +
                "• Hitching a trailer whose tongue sits higher than the hitch no longer drives it into the ground and throws it. It tips down onto the hitch on its wheels, as when you wind the jack down. Before, the whole trailer was pushed straight down, wheels and all, as much as 36 cm into the dirt." + "\n" +
                "• Repositioning (or towing) a truck with a trailer on no longer flings the trailer. It was set down dead level behind the truck whatever the ground did, so with the ground rising behind, its wheels started in the dirt. Now it's set on its wheels on the ground behind, and a friend's game can't pull it back to where it was." + "\n" +
                "• Multiplayer: your friend no longer sees your bucket's load in the wrong place (a heap floating by the cab), or still in the bucket after you've dumped it. Their game found the bucket by counting the machine's parts, and on their copy the driver sitting in your cab is one more part, so it counted to the wrong one. Now it finds the bucket by name." + "\n" +
                "• Multiplayer: machines and players no longer fall seconds behind while a big excavator digs. All the dug ground, grains and clods were queued up in Steam ahead of everyone's moves (up to 8 MB of it). Now only about a sixth of a second of it goes into Steam's queue at a time, the rest waits its turn, and the moves go straight past it." + "\n" +
                "• Dozers and excavators sat up on a ridge of loose dirt with their tracks off the ground squash it down under them and drive off, the heavier the machine the quicker. Before, the dirt gave way 5 cm at a time and they sat there stuck. The 5 t excavator still needs help off a ridge much taller than the gap under it." + "\n" +
                "• Digging no longer drags the frame rate down: the game stopped re-working a machine's balance every time its boom, stick or bucket moved." + "\n" +
                "• Standing by a river or on a high hill with a lot of water in view is much smoother: the water is worked out on several processor cores and never holds a frame up." + "\n" +
                "• Machines are solid where they're drawn. The counterweight, house, cab, boom, stick and buckets were a few rough boxes that stood off the steel in places and left bits out. Now each is made solid from its own drawn shape: a bucket is open inside right down to its plates, and the counterweight hits a bank where you see it hit." + "\n" +
                "• A bucket set down off the quick hitch lies on its real shape too, not on a box round it." + "\n" +
                "• Those shapes are joined into a few dozen per machine, so a site full of machines runs as smoothly as before. Fitted piece for piece, they made the physics about 60 times slower with 16 machines working." + "\n" +
                "• On the loaders and skid steers, the dirt you cut comes into the bucket at the cutting edge instead of turning up at the back of it." + "\n" +
                "• The bucket counts all the clods lying in it. Clods resting in the bucket weren't counted, so the fill meter and the load's weight read about a tenth of what was really in it." + "\n" +
                "• The dirt in a swinging bucket is drawn where it really is. It was drawn a few centimetres to one side, more or less each frame, so it shook, poked through the side plate, and jumped as a swing or a dump started and stopped." },
            new Post { date = "Update 103  ·  Dec 3, 2026", title = "Swap buckets by hand, a curl that feels the dirt, smoother clods and trailers that sit down",
                body =
                "• Swap buckets for real. The machine's menu has Unload the clean-up bucket (or the digging one): it's set down on the ground in front of the machine. The quick-hitch key (X / pad Y) now lets go of the bucket on the hitch, and it drops to the ground. Line the open hitch up over the other bucket and press the key again to lock it on. Then Store the old bucket from the menu. Loose buckets are saved and seen by friends." + "\n" +
                "• With no bucket on the hitch, the arm still works but nothing digs." + "\n" +
                "• A buried bucket curls in slowly the more dirt it's cutting, but it never gets stuck. A full curl through a deep bite on the 20 t takes about three seconds against two in the air. Skimming the grass off the top with the stick goes at nearly full speed. Before, a bite deeper than about 70 cm stopped the curl dead, as if it had hit rock." + "\n" +
                "• Dirt you cut lands inside the bucket again. A mistake in Update 102 put about two thirds of every bite on the ground beside the cut." + "\n" +
                "• Dirt sliding out of the bucket as you tip it no longer jumps. It used to stand still against the steel and then catch up all at once." + "\n" +
                "• Falling clods move smoothly every frame. Between updates from the graphics card they were drawn without gravity and caught up with a jerk. At a normal frame rate they strayed up to 13 cm off a smooth fall; now about a millimetre." + "\n" +
                "• Stop the stick hard and push it back out with a little dirt in a flat bucket, and the dirt flies out with the swing of it. Ease off gently and it stays in." + "\n" +
                "• Hold the bucket flat with its mouth up and pull it in teeth first, and it skims a layer off the ground into the bucket. Before, the arm stalled and nothing was cut." + "\n" +
                "• Slam the stick the other way and the ram stops at once, as real hydraulics do. Let go or ease off and it still slows down over a moment, so a load rides along as before." + "\n" +
                "• Trailers sit lower on their springs with a machine chained on, as much as the weight should push them. The 20 t pushes the 10 t gooseneck down about 11 cm, and the 5 t pushes the tilt trailer down about 7 cm. Before, they only sank when you pressed down on them with the bucket." + "\n" +
                "• The clean-up bucket holds about a third more than the digging bucket (1.86 m³ on the 20 t). It read three times as much before." + "\n" +
                "• Towing to the fuel pump no longer parks the truck and bowser on top of the pump's roof." },
            new Post { date = "Update 102  ·  Dec 3, 2026", title = "Buckets built from their real shape, no holding force, a quick hitch, and mountains at the map's edge",
                body =
                "• Excavator buckets are built from their real shape. The steel the dirt lands on used to be a set of blocks around the bucket that stuck out past the drawn bucket by a third to a half of its size, so the back of the bucket always looked empty and clods hung on the outside of it or seemed stuck to its bottom. It is now thin plates laid on the bucket's own faces on every excavator, in every paint. The dirt fills the bucket right to the back wall, and none comes through the sides or the floor." + "\n" +
                "• Nothing holds the load in the bucket any more. There was an invisible force pulling the dirt along with the bucket. It is gone: the steel and the dirt's own stickiness keep the load in. Damp and wet ground and clay hold together more than dry dirt. Jerk a half-full bucket back and forth (sluffing) and the loose dirt comes out." + "\n" +
                "• The dirt you cut now comes loose inside the bucket, just behind the cutting edge, the way dirt rolls into a real bucket. It used to appear on the ground and get pushed up through the steel, and much of it ended up outside the bucket." + "\n" +
                "• Curled right in, the bucket lies on its back and a heaped load pours out over the back wall, as on a real machine. Ease the curl off a little to carry a heaped bucket." + "\n" +
                "• The arm and swing pick up speed and slow down over a moment (about a fifth of a second for the bucket, up to seven tenths for the swing on the 20 t) instead of jumping to full speed in one frame. It feels a little softer on the sticks, and it stops the load being thrown about." + "\n" +
                "• Saving no longer empties buckets. An auto save in the middle of a swing used to turn the bucket's load back into ground; it now stays in the bucket." + "\n" +
                "• Each excavator's bucket size in the shop is now what its drawn bucket really holds. The Arctic and Blackout 20 t carry a smaller bucket (1.0 m³) than the Quarry Pro (1.4 m³)." + "\n" +
                "• Excavators have a quick hitch. Press X (pad Y) in the seat with the bucket empty to swap to a wide, smooth-edged clean-up bucket, and press again to swap back. Each machine has its own, in its own paint." + "\n" +
                "• The 10 t gooseneck trailer takes the 20 t excavator. It is over its rating, and the trailer says it's overloaded; the truck pulls it and stops it slowly." + "\n" +
                "• Dump boxes show their real size. A box filled level with its sides reads full, and a heaped load reads over 100 %. The 10 t truck used to read about half full when it was full to the brim. The 10 t gooseneck and 7 t tilt trailers now carry what their names say." + "\n" +
                "• The bucket fills more slowly and the arm slows in a hard bite: the digging bucket is half full after about 0.8 s and nearly full after about 2 s, and the clean-up bucket takes about 3.5 s. Curling the bucket has more power than pulling the stick, as on a real machine." + "\n" +
                "• Loose dirt is lighter, 1350 kg a cubic metre (was 1800), and scoops up faster than unbroken ground." + "\n" +
                "• Clods no longer shoot up out of a heap you're pushing or pulling: they rise a quarter of a metre at most (was up to three quarters)." + "\n" +
                "• The ground you scrape is left smoother. Clods settle into an even layer, and the clean-up bucket's edge levels the strip behind it like a grader." + "\n" +
                "• The 22 t and 66.5 t dozers' blades swivel left and right again, like the small dozer's." + "\n" +
                "• Tracks and tyres no longer throw dirt and dust on the highway or paved roads." + "\n" +
                "• Excavators no longer have foot levers or pedals: your feet rest on the cab floor. Cabs no longer show a second, frozen copy of the joysticks and pedals you actually work." + "\n" +
                "• The Compact Track Loader's rubber tracks run when it drives, and its drive wheels turn with them." + "\n" +
                "• The map ends in a ring of tall mountains. Each end of the highway runs into a closed tunnel with a Coming Soon sign and a barrier, and the highway bridges are solid to walk and drive on. You used to fall through the bridge at the end of the map." + "\n" +
                "• Land for sale near the map's edge is not buried under the new mountains: the mountains rise behind the lots, as a cliff where a lot runs right to the edge." + "\n" +
                "• Your digging is recorded to a file, diglog.csv, next to your saves (the last ten minutes of digging), so you can send it if a dig feels wrong." + "\n" +
                "• No more hitches driving with the water and dig-able ground set right out. With every distance at its most, the river water read the ground for each new piece of it by asking every piece of dig ground in turn (over a hundred of them), up to 70 ms in one frame. It now finds the right piece straight off. Driving at 25 m/s in the test: worst frame 29 ms (was 80), no frames over 50 ms (was 10); at 60 m/s worst 34 ms (was 61)." + "\n" +
                "• Each new piece of dig ground is quicker to make (24 ms in all, was 62): what's crown land is worked out in blocks, not square by square, and the hills under it are read from the one landscape tile they're on." + "\n" +
                "• The autosave doesn't freeze the game. It held everything still for most of a second (22 times in one log). The world is now gathered up in the frame (16 ms in the test) and squeezed and written to the file alongside the game. The file is the same as before, byte for byte. Saving by hand still waits for the file, so you know it's done."
            },
            new Post { date = "Update 101  ·  Dec 2, 2026", title = "A tailgate that comes off, a gooseneck you can back up, hollow culverts, higher booms and a proper seat",
                body =
                "• The pickup's tailgate comes off for the gooseneck. Fit the gooseneck ball in the box and the tailgate is taken off and strapped down flat on the box floor behind the ball. The trailer's neck used to run straight through it. Take the ball out and the tailgate is hung again." + "\n" +
                "• Backing up with a trailer works. The anti-sway that keeps a trailer straight on the road was also holding it straight at walking pace: at full lock a gooseneck took 5 seconds to start turning. It now only comes in above about 10 km/h going forwards (all of it by 30). Backing up, the trailer turns as soon as the truck does (30 degrees in 1.7 s), and on the road it's as steady as it was." + "\n" +
                "• Culvert pipes laid end to end are held. A bucket, blade, tracks or a friend's machine can't knock a joined culvert about any more, nor a single pipe with fill over it. Lift them with the chain as before. They used to be knocked loose, and one with silt washed in round it was dragged down through the ground. No block falls through the ground now: one found under the dirt is put back on top." + "\n" +
                "• Culvert pipes are hollow. You can see through an empty one, and when the creek runs through it you see the water in the pipe, moving, and pouring out of the low end." + "\n" +
                "• Fuller buckets. An excavator's bucket took itself for full by how much it had cut, not by what was in it. Where a lot of the cut dirt slides past (loose heaps, shallow drags) it stopped cutting with the bucket half empty and dragged like a full one. It now goes by what's really in the bucket. The 5 t dragged through a low loose heap came up with 41% of a bucket; the same drag now fills it." + "\n" +
                "• The new excavators' booms lift 10 degrees higher (55, was 45), on the 5 t, 20 t, 20 t High & Wide, 50 t and 100 t. The boom cylinders' barrels are longer so the rods stay inside them at the top." + "\n" +
                "• You sit properly in the new excavators. The seat was almost on the cab floor, so your knees came up to the joysticks and your shins went through the levers. The seat, its post and the joystick consoles are raised, the cab roof is higher where it needed to be, the model's own fixed travel levers (right under your thighs on the 5 t) are gone, and your feet rest flat on the floor." + "\n" +
                "• Controller buttons in the hints. Touch the controller and every hint on screen names the controller's buttons (Y, RT, R-stick down...); touch the keyboard or mouse and they name the keys again." + "\n" +
                "• The loading screen comes up at once. Loading a world, starting a new one and leaving to the menu used to freeze on the menu for several seconds before anything showed. The loading screen is now up straight away and says what it's doing (building the land, putting the ground back as you left it, parking the machines). The work itself takes as long as it did." + "\n" +
                "• The tilt-deck trailer's deck now comes right down. Tilted, its back edge stopped 0.3 m off the ground, a step to climb; it tilts to 14 degrees (was 10.5) and the edge is down."
            },
            new Post { date = "Update 100  ·  Dec 2, 2026", title = "Dust off the digging, drivers that are saved, and big excavators that stay put",
                body =
                "• Dust where the steel bites. An excavator's teeth, a dozer's or grader's blade and a loader's bucket put up dust the colour of the soil as they cut: more the faster they go through the dirt, less on wet ground, none under water. A dumped bucket puts up a puff where the dirt lands, on the ground or in a truck's box." + "\n" +
                "• Hired drivers are saved with the game. Load a save and each driver is back on their truck with their dump spot, parking spot, job, trips and pay. The truck is stopped where it was when you saved: send it again from the phone." + "\n" +
                "• Swinging the back of a big excavator into a bank no longer throws the machine. The 50 t was tipped 25 degrees by it and the 100 t 17; both now stay level (about 1 degree). The counterweight stalls against the bank, and with the full stick it shears the bank away. The dirt goes out onto the bank past the counterweight, with dust, instead of rolling back down under the machine's own tracks and lifting it." + "\n" +
                "• The 20 t no longer keeps clods stuck in the steel by its bucket's hinge. A few dozen used to ride there through a swing and a dump; they now drop back onto the load or out with it." + "\n" +
                "• New setting, under Graphics: Rocks simulated out to. Loose rocks nearer than that roll and can be pushed; further off they lie still, exactly where they are. It was fixed at 35 m; you can set it from 15 m (more frames a second) to 80 m." + "\n" +
                "• The road from town now joins the road across the field properly. The town road stopped square and the field road left from under it at a sharp angle, with a corner sticking out. It now carries straight on at the same width and height and sweeps over to the mine in one long curve." + "\n" +
                "• Hired drivers see the pits you dig. A driver looked at the ground every 4 m, so it drove straight into a narrow pit or trench and sat there stuck. It now looks every 1.3 m on dig-able ground and goes round pits and heaps."
            },
            new Post { date = "Update 99  ·  Dec 2, 2026", title = "Hired drivers, a new fleet in your colour, working lights, and a lot more frames",
                body =
                "• Hired drivers for your dump trucks. Open the phone and pick Drivers: every dump truck you own is listed. Hiring a driver for one costs $250, then $40 a trip. Pick on the map where it dumps and where it parks, then send it off. It can haul what you load into it to your dump spot, take pay dirt to the wash plant (it lines up, backs up the ramp and tips into the hopper), or fetch gravel, sand or topsoil from the landscape supply and tip it where you said. It finds its own way along the roads and across the field, backs out and tries another way if it gets stuck, and goes round a machine parked in its path. In town it keeps to the streets, comes into the supply yard from the street, and backs out and round like out of a driveway. Drivers aren't kept in save files yet: hire again after loading." + "\n" +
                "• The fleet is now 5 t, 20 t, 50 t and 100 t, plus the high and wide 20 t. The old in-between sizes are gone from the dealer. A save that had one loads with its replacement." + "\n" +
                "• Pick a colour when you buy. Each paint is its own styling, not just a colour: the orange one has a bush bar. The grader, the mixer and the bowser come in one paint only." + "\n" +
                "• Working lights. Each machine's lights shine from where the lamps really are on that model, on the part they're fitted to: boom lights go up and down with the boom. Head and work lights come on when you get in (N turns them off and on), brake lights when you slow or stand on the brakes, reverse lights going back. The machine you're in casts shadows from its lights, so your bucket and the dirt falling from it show up in the beams." + "\n" +
                "• Machines carry their weight where it is. The boom, stick and bucket are about a seventh of an excavator, and a full bucket weighs on the end of the arm. Reach out and that side's tracks load up; perched on a hump you tip the way the arm goes. Press a flat bucket on the ground and it packs the dirt a little, then lifts the machine, and you can swing or pull yourself along on it." + "\n" +
                "• Dozers cut into a hillside. Widening a road cut into a bank, the blade used to ride up onto the bank and lift the whole machine. Now the end in the bank cuts, like the corner of a real blade with the machine's weight on it. Loaders, skid steers and dozers all push back when you drive into a pile." + "\n" +
                "• Buckets empty all the way. On the new excavators part of a dug load stayed stuck in the steel by the bucket's hinge when you opened it, and more was pinched behind a hidden plate. Both are fixed: open the bucket and it all pours out. The dump marker now shows where the dirt really comes down: it slides out as the bucket's mouth tips over, before the bucket is fully open, so with the stick reached out it lands nearer than the old marker said." + "\n" +
                "• The wheel loader no longer rears up when you curl a full bucket back in a pile. Its springs were standing on the bucket's own hidden rock plates. The same fault could lift any machine whose bucket came in close over its wheels or tracks. A curled bucket also keeps pushing the pile ahead of it now, so the pile still holds the loader back." + "\n" +
                "• Rocks no longer pop up 5 cm and reset. A rock far from you lies still exactly where it is, not simulated. Come near, or drive a machine near, and it becomes a real rock again in the same place. Moved rocks are saved, and they're the same on both games in multiplayer." + "\n" +
                "• Erosion you can see. Where running water is cutting loose dirt it kicks bits up, and what it's carrying drifts along with the current. The dirt is laid down on the bed further on, where the water slows." + "\n" +
                "• Splashes are smaller, fewer and more see-through, sized by what went in: you jumping in is a small splash, a dozer tracking through is a big one. They follow the water's surface and its current now, they don't lie flat in a creek." + "\n" +
                "• Tracks and tyres kick up dirt and dust as you drive, more off loose dirt and more the faster you go. New sounds: splashes, clods thudding down, stones knocking." + "\n" +
                "• You can walk up steeper dirt: banks and heaps up to about 58 degrees." + "\n" +
                "• Your hands and feet sit on the controls in every cab, fingers wrapped round the levers. The seats in the dump truck, pickup, compact loader, skid steer and small dozer were raised to fit." + "\n" +
                "• The town's streets and the road to town have their lines, and the road now carries on across the field to the heavy yard. The ground under it can't be dug." + "\n" +
                "• A lot more frames on a big save. On a save with a creek running through dug ground, standing or driving took 20.8 ms a frame and now takes 8.1 ms; digging took 29.9 ms and now takes 13.4 ms (measured in the editor on a real save). What changed: all the dig grounds share one slice of each frame for settling dirt, where each took its own. The creek's endless washing and settling takes a small share while you aren't digging. Ground you're digging is redrawn 30 times a second, not every frame. Parked excavators cost almost nothing. And the game makes a tenth of the memory garbage, so the half-second freezes from cleaning it up are gone." + "\n" +
                "• With vsync on, a frame that just missed the screen's beat used to wait for the next one, so 100 frames a second showed as 72 on a 144 Hz screen. While the game can't keep up it now shows frames as they're ready, and goes back to vsync when it can." + "\n" +
                "• Multiplayer: a friend sees your machine's lights go on and off, sees the metal detector in your hand, sees the dirt your machine kicks up, hears the dirt you dump land, and sees and hears a hired driver's truck going about its work. Parked machines keep up now: dirt loaded into a friend's parked truck, or a parked machine that got shoved, shows on the other game within half a second (before, it could take many seconds). A rock a friend pushed that hasn't quite stopped creeping can be scooped up."
            },
            new Post { date = "Update 98  ·  Nov 29, 2026", title = "Culverts, water that washes dirt away, trees you can bury, and a bucket that pours",
                body =
                "• Culverts. The block yard now sells concrete culvert pipe in 8 ft sections, 24 inch and 36 inch. Haul them out, lift them with an excavator's chain like the wall blocks, and set them down end to end in a creek bed. Sections lying end to end in a line are one culvert, and the water runs through it from the high end to the low end. Fill your road over the middle and leave both ends sticking out of the dirt. Look at a pipe to see how much water is going through. If an end gets buried it stops and says so. A pipe only carries so much: a 36 inch pipe takes about a cubic metre a second, so a big creek needs two side by side, or the water backs up and runs over the road." + "\n" +
                "• Running water now washes loose dirt away. Dirt you've dug, dumped or pushed into fast water (quicker than about half a metre a second) is carried off downstream and settles where the water slows. A plain dirt dam holds still water, but once the water runs over the top it cuts the crest down and breaks through. Mix gravel into the dirt and it holds: with a quarter gravel or more it doesn't wash at all, with less it washes slower. Ground that was never dug, like the banks and the river bed, doesn't wash." + "\n" +
                "• You can bury a fallen tree. Dirt dumped on a tree lying on the ground used to lift it, so it floated up on top. Now the dirt holds it where it lies and covers it. Branches that end up under the dirt are pressed flat and stay flat; ones still sticking out stand as they were. A buried tree stays put until you dig it out: once most of the trunk is clear a machine can shove it or a thumb can pick it up again." + "\n" +
                "• The root ball a tree tears up when it falls is smaller: about a metre across on an ordinary tree, where it was 1.7 m, and the hole it leaves is smaller to match." + "\n" +
                "• No more pop when you dump the bucket. The bucket used to freeze its load in place and then let it all go at one angle. Now each clod stays loose and is held in by a force, strong while the bucket is anywhere near upright and fading as the mouth tips over, so the first clods start to slide and the pour builds up. It starts pouring a little later than before." + "\n" +
                "• The dirt on the bucket no longer shakes when you swing or curl. The arm moved once per drawn frame while the clods are worked out 50 times a second, so they saw the bucket lurch and stall. They now see it move evenly, and a full bucket still carries its load round a swing and a hard stop."
            },
            new Post { date = "Update 97  ·  Nov 29, 2026", title = "Poles clear of the truck, a pump you can see working, and road lines that don't flicker",
                body =
                "• The line truck no longer stands a pole up through itself. With the boom still on its cradle the tip sits over the truck's own body, so pressing R dug the hole under the truck and it got stuck on the pole. Now R does nothing until the boom is swung out to the side, and it won't set a pole on the truck or within about a metre of it. It tells you why." + "\n" +
                "• The water truck's pump now takes its water from right round the hose end, so the water there is drawn down and the rest runs in to fill it. While it's sucking you see the water swirl down into the hose end. A small pond drops by what you take out of it: a full 7,570 L tank out of a 10 m by 10 m pond is about 7.5 cm. A river or a lake is far too big to see drop." + "\n" +
                "• The highway's painted lines no longer flicker or look dotted far off. They used to be thin strips laid on the road, thinner than a pixel in the distance. Now they're painted into the road's own surface, so they fade smoothly with distance. The middle line is a 3 m dash every 12 m."
            },
            new Post { date = "Update 96  ·  Nov 29, 2026", title = "A water truck, a line truck, crashes that count, and tailgates that swing",
                body =
                "• New at the dealer: a 2,000 gallon water truck. It's about the size of the 10 t dump truck, on a single rear axle with duals, with a 7,570 L steel tank, a 3 inch pump off the engine (about 1,500 L a minute) and 30 m of hose on a reel at the back. Get out and look at the pump panel at the back on the right. Take the hose off the reel, walk it to a creek, a pond or another water truck's hatch and drop it in (press the interact key with nothing in front of you). Then set the pump to suck in or pump out from the panel. Set the reel to free-wheel to walk the hose out, lock it to keep it where it is, or retract to wind it back in. A full tank weighs 7.5 t more." + "\n" +
                "• New at the dealer: a line truck (a digger derrick) with a rack of four 40 ft poles. Park it, swing the boom with the arrow keys, run it out and in with E and Q, put the boom tip over the spot and press R. It digs the hole 6 ft deep with its auger, picks a pole off the rack and stands it in. A pole within 70 m of the highway's power line, or of a pole that's already wired, gets its three wires run to it by itself, so you can run power out pole by pole. R over a pole pulls it back onto the rack. The truck won't drive with the boom off its cradle. Buy more poles from the truck's menu." + "\n" +
                "• Trees now care how fast you hit them. A 10 t truck that just leans on a tree from a stop doesn't uproot it. Crash into one at speed and it goes over, the truck loses speed and gets knocked off its line. Same for every machine: the heavier and faster, the bigger the tree it can take down." + "\n" +
                "• An unlatched tailgate now swings on its hinge like a real one. It hangs straight down as the box tips, swings out slowly, sways when you stop or start, and gets pushed open by the load coming out. Latched, it stays shut." + "\n" +
                "• The bucket curls in properly when it's buried. Before, a bucket pushed down into the dirt could get stuck and wouldn't curl, so you lost most of the load lifting it out. Now it curls through the dirt about as fast as in the air and comes up full." + "\n" +
                "• Stopping a swing with a heaped bucket no longer flings the dirt off the top. It used to trail behind and then shoot off the bucket the moment the swing stopped." + "\n" +
                "• The big rocks lying about in the country are real rocks now, up to about 6 m across, at granite's weight. A small excavator can't budge a big one; the 150 t shovel can." + "\n" +
                "• Forest roads: bridges meet the road with no gap or step, roads climb hills in long, gentle lines without zig-zags, a road that branches off another follows the ground and joins it cleanly, and grass no longer pokes up through them. A road that would have to switch back on itself to get up a hill isn't laid any more, so a few lots don't get one." + "\n" +
                "• The highway's painted lines no longer look dotted in the distance or flicker as you move." + "\n" +
                "• The cab screen's purple edge is now black, and the screen sits on a small black mount on the dash in every machine." + "\n" +
                "• Fewer stutters going fast across the country. The grass growing ahead of you and the dig ground being made used to land in the same frame; now they take turns, and the grass checks where its tufts go all at once on the other cores. What can't be dug under a new piece is worked out alongside the frame too, and the dig ground getting finer or coarser as you come and go now shares the redraw time with everything else (it could take 25-35 ms on its own). In the test, a 60 m/s run across the map went from 39 frames over 50 ms (worst 95) to 1 (worst 51), driving at 25 m/s from 8 (worst 78) to none (worst 33). The lag log now also says how many grains there are and how many are awake." + "\n" +
                "• Digging with the big excavators is smoother. Each physics step the machine checks up to 10 000 points of the bucket's steel against the ground, and each check asked the engine for the ground's size: 3-4 ms a step, and a slow frame has three steps. It's kept now; in the test the 50 t digging went from 10 ms a frame for the machine to 4.5, the 70 t to under 2. New ground out in the country is drawn a few bits a frame (the hills stay till it's all there), and the grains go idle once the last of them is gone."
            },
            new Post { date = "Update 95  ·  Nov 29, 2026", title = "Forest roads to the land, a look at each lot, and excavators that don't beach",
                body =
                "• Dirt forest roads now run out to most of the lots for sale off the highway. Each one is made with the map: it leaves the highway (or branches off another forest road), winds round the steep hills, fords the creeks, crosses the rivers on timber bridges, runs along the lot lines and stops at the lot's edge. Lots up hills too steep for a road have none, and their page on the phone says so. They're cut into the hillside, so you can drive them in a 3/4 ton and go looking for land. The lot's For Sale sign stands beside the road where it ends. They're on the map (M) as light brown tracks." + "\n" +
                "• The phone's Property page now shows a picture of the lot from above, with its edges in blue, the sign as a red dot, and you as a white one when you're close. Under it there's a list of what the lot has going for it and against it: a road to it or none, water, flat or steep ground, size, trees, boulders, crown land next door." + "\n" +
                "• A Show property lines button on the lot's page draws a blue line on the ground all the way round its edges, so you can see where your land stops. Press it again to hide it." + "\n" +
                "• The lots are gone from the compass at the top of the screen. They're still on the map and the phone." + "\n" +
                "• An excavator beached on a couple of humps of dirt now squashes them. When its weight is on its belly and not its tracks, the dirt under it gets pushed out to the sides, so it settles back onto its tracks and drives off." + "\n" +
                "• Swing the back of the house into a bank and the counterweight now hits it. The swing stalls and the hydraulics groan. A little stick just stops there; give it the full stick and it shoves the dirt out of the way, slowly, and comes round." + "\n" +
                "• The bigger stones in the river beds are real rocks now. Near you they can be shoved, rolled, dug out and loaded, like the boulders out in the country. The little ones are still just gravel." + "\n" +
                "• Fixed water sometimes showing over dirt that was a hair higher than it. A thin film of 1 or 2 cm running over bumpy dug dirt was drawn as a sheet the dirt poked through. It's still there, and it still runs and wets things; it just isn't drawn."
            },
            new Post { date = "Update 94  ·  Nov 29, 2026", title = "No more frame drops digging with a full bucket",
                body =
                "• No more stutters running or driving fast across the country. All the land round you can be dug, and as you moved into new ground the game made the next 28 m piece of dig ground in a single frame: 60 to 110 ms, a hitch every time you crossed into one. Now each piece is made a step a frame (its heights, what can't be dug, the river bed and rock faces, crown land, then the piece itself, then the hills round it), the longest step about 10 ms. The trees and rocks that turn real as you come near are done a few at a time too. In the test, carrying the camera across the map at a run went from 18 frames over 50 ms (worst 127) to none (worst 33), and at a fast drive from 58 (worst 115) to none (worst 40)." + "\n" +
                "• The lag log now writes the slow frame itself. Unity times a frame from when it reaches the screen, a frame or two late, so the log used to say what the frame after the slow one did: lots of 63 ms frames whose parts came to 20 ms. It keeps the last few frames now and writes the slowest, and says when trees and rocks were made real." + "\n" +
                "• Digging with the big excavators no longer drops you to 20 fps. A full bucket can't take any more dirt, and what it cut past full was meant to be shoved aside next to the bucket. When the bucket's back hadn't scraped anything that moment, there was nowhere set to shove it, so it went to the map's zero point, in the mine. A heap grew there, and every frame the game redid the solid ground for the whole stretch from your hole to that spot: 400 000 points, about 25 ms a frame. Now that dirt spills off behind the bucket, into the cut it has just made. In the test, curling a full 70 t bucket in the bank went from 66 ms frames to 18." + "\n" +
                "• Smoother digging on the corner where pieces of the landscape meet. Each piece of dug ground used to redraw its own two or three bits a frame, so on a corner four of them all did it in the same frame. Now they share the time and take turns. In the test, three pieces dug all over at once took 9 ms a frame where before they took 23." + "\n" +
                "• A friend loading your truck: their bucketful now lands in your box as clods, not the old smooth heap you only saw turn into clods once you tipped it. Their game hands the dirt to yours (it's your truck), and dirt coming into the box now brings the clods over to it, on your game and theirs." + "\n" +
                "• The lag log now says how long the digging's own jobs take each slow frame: the clods' steps and their drawing, the ground's settling and redrawing, the falling clods and the excavators. So if a frame drop is still there, your log shows what it is."
            },
            new Post { date = "Update 93  ·  Nov 29, 2026", title = "A load that rides the swing, and trucks that take clods",
                body =
                "• No more jitter swinging straight out of the dig. A bucket being curled in now holds its load against its back, the way a real one does. Before, it only counted as holding the load once its mouth faced up, so right after a dig, while you were still curling in, the load sat on slick steel as if it were being dumped, and a swing threw it about. The load also locks in as soon as the bucket stops cutting, not only once the teeth are well clear of the ground. In the test, the 70 t now keeps about twice as much in the bucket through that swing, and once curled the load rides still." + "\n" +
                "• A dump truck parked beside the excavator takes clods into its box straight away. Parked just past the edge of the area the clods are worked in, its box showed the old smooth heap until you raised it; now a truck within reach of the bucket brings that area over to it." + "\n" +
                "• A full bucket fights you less. It still won't cut more than it holds, but it barely drags, and nothing holds back the curl: curl a full bucket in and it comes round and out of the bank. In the test, the 70 t curled a full bucket all the way in where before it only got halfway in 8 seconds.",
            },
            new Post { date = "Update 92  ·  Nov 28, 2026", title = "Smoother host, real country trees and rocks, steel the clods can't see through",
                body =
                "• Faster with a big heap of clods about. The host's lag log showed the ground under a heap being redrawn every single frame (three to seven pieces at 3 ms each) as its clods turned back into ground. Ground that's only settling (clods landing, slopes slumping) is now redrawn a few times a second; dug ground still shows at once. Fewer memory clean-ups too." + "\n" +
                "• A loaded world comes to rest within a few seconds and then costs nothing (checked on a copy of your world)." + "\n" +
                "• Shoving the arm down into the ground no longer carves a hole full of clods. A bucket that's heaped full can't cut more: driven on into the bank, the arm stalls at the hydraulics' limit. In the test, one push of the 70 t's stick used to cut 50 m³ into 32,000 clods; now it makes a couple of hundred." + "\n" +
                "• The clods meet the steel you see. The bucket's side plates follow their slanted front edge in fine slices (dirt no longer rests in the air beside the bucket), and each tooth is its own point, so dirt goes between them. The bucket's linkage no longer counts as a shelf inside the mouth, so a tipped bucket empties. Loaders, dozer blades and excavator arms push clods with the shape they're drawn, not one big box." + "\n" +
                "• The skid steer and wheel loaders feel the pile. Drive into a heap flat out and the dirt in front of the bucket holds you back: an empty bucket slices in, a filling one pushes harder, and a full one stops at the pile instead of going through or over it." + "\n" +
                "• Out in the country the trees and rocks round you are real now: knock the trees over, shove, dig out and load the rocks. They're made real as you come up to them. Saves and friends' games keep track of them." + "\n" +
                "• Knocked-over trees no longer blow apart: their branches don't push on each other, and a piece that starts in the ground eases out instead of being fired out." + "\n" +
                "• Water splashes: a machine in the river splashes only where its wheels, tracks and bucket meet the water, not off every part of its body. The 30 t loader in a river no longer lags." + "\n" +
                "• No more column of water shooting up at the edge of the map." + "\n" +
                "• Little dump trucks out in the country take clods into their box, not the old smooth heap." + "\n" +
                "• The highway on generated maps no longer has grass coming up through it on the bends.",
            },
            new Post { date = "Update 91  ·  Nov 28, 2026", title = "Heaped buckets that spill over, and clods that push back",
                body =
                "• A bucket holds a heap now, not a block. Past the rim it holds what a heap of loose dirt holds, sloping up at about 35 degrees from its edges. Fill it past that and the rest rolls off over the sides as you lift it, before it's far off the ground, the way a real one does. Before, what counted as in the bucket ran straight out from the rim to the corners, so a bucket held a square block of dirt stacked high above its edges." + "\n" +
                "• There's no limit on how full a bucket gets: drag it on through the dirt and it fills to a heap. In a test with a long cut, the 150 t came up holding about twice its rated 12.5 m³, the 70 t a heaped 5.4 m³." + "\n" +
                "• Fewer stray clods: only what the bucket's mouth slices off turns into clods. What its back and sides scrape is shoved aside as ground, as it was before grain dirt. And when a lot was cut at once, some of it could go missing instead of coming out a moment later; now it all comes out." + "\n" +
                "• The clods push back: shoving a full bucket on through a heap of loose clods slows the arm, as cutting into the ground does. Before, on grain dirt, only the ground held the arm back.",
            },
            new Post { date = "Update 90  ·  Nov 28, 2026", title = "Multiplayer: every clod the same on both games",
                body =
                "• In a game with friends the dirt is now the same clod for clod. What's in your friend's bucket on their screen is in it on yours: the same clods, in the same places in the bucket (in a test, 603 of 603, none more than half a centimetre out), riding with it as it swings. When they dump it, the same clods fall the same way and lie where they lie on their game; the clods off a dozer's blade, a loader's bucket, a truck's tailgate or a caving trench wall are the ones their game has, too." + "\n" +
                "• Multiplayer now has the grain dirt single player has: digging with an excavator, the bucket's load is real grains, and a truck box holds them, as on your own. Before, with a friend in the game, it went back to the old clods, and each game made up its own for the other's machines (a heap in their bucket, and clods poured out of it from how much had gone), so what you saw was never what they saw." + "\n" +
                "• How: each game runs the dirt of the machines it's running and sends it to the others fifteen times a second, only what's changed (a clod lying still is sent once, one riding in a bucket only when it shifts in it, one in the air only when it's no longer where its speed and gravity would have it), and the others draw it as it is, moving it on between messages the same way. Where it comes to rest it turns into ground, and the ground is sent as before." + "\n" +
                "• Fixed: a heap your friend pushed wouldn't go, caving in and building itself back, and dirt seemed to come from nowhere. Both games were settling the same heap (its dirt sliding, its walls caving) and sending it to each other, each undoing what the other did, and a wall that caved on both landed twice. Now ground a friend's game has just sent is theirs to settle for a moment: your game leaves it be. In a test, while one game pushed a heap the other sent back 1,541 squares to its 51,940, the heap ended the same on both and stayed put." + "\n" +
                "• Fixed: after digging a while together everything got later and later, till the dirt seemed not to sync at all. That fight sent the heap back and forth without end, and the messages piled up behind it. And if the connection does fill up, the clods now wait their turn: the ground goes first, the clods catch up after." + "\n" +
                "• Fixed (same day): loading a well-dug world took for ever. The loaded ground was treated as a friend's, square by square, and the list of them was looked through in full for every one. A test world now loads in under a second." + "\n" +
                "• Fixed: with a friend digging, clods hung in the air in columns where their bucket had been. Once a bucket was opened to dump, what was still in it went to you as loose clods standing where they were, and stayed there as the bucket moved on. A bucket's load now rides in it on your game whether it's carrying or dumping." + "\n" +
                "• Fixed: clods your friend dug stayed lying about on your game long after they'd gone into the ground on theirs. When the last of their clods turned into ground, their game stopped looking at them, so you never heard those had gone. In a test with the 70 t: 12 seconds after a dump there were 1,598 left on the friend's screen and none on the digger's; now they go together." + "\n" +
                "• Fixed: your grains flying everywhere with a friend's machine near your digging. Their machines move on your game in steps, as their positions come over the network, and steel jumping into the grains flung them. Now only your own machines push your grains." + "\n" +
                "• A clod falling on your screen keeps falling to the ground when a message from your friend's game is late (it stopped in the air after a third of a second), and a clod in a bucket is sent again only when it's shifted a centimetre, not every few millimetres, which was most of what a big bucket sent.",
            },
            new Post { date = "Update 89  ·  Nov 28, 2026", title = "Multiplayer: the country's dirt and the rivers' water shared",
                body =
                "• No more towers in multiplayer. Each piece of dig ground out in the country goes by where it is, but it was also being counted in with the mine's grounds by its place among whichever pieces each game had made, and the two games had made different ones. So a friend's digging was written into the wrong piece on your game: spikes and pits stood up out of the ground (and out of the rivers), and their real digging didn't show where it was. Now a piece of country ground is always the same piece on both games. (A save made with pieces of country ground had the same mix-up on loading: fixed too.)" + "\n" +
                "• No more big blob in front of a friend's dozer. The clods you see rolling off a friend's blade are only for show (the dirt itself comes as their ground), but where one came to rest off the dig ground it was making a real pile of dirt, which was then sent to everyone and grew with every push. Now they never become real dirt." + "\n" +
                "• A friend digging far off from you in the country: their digging is there, as deep, when you get there, and the ground round it is just as on their game. The piece of ground they're working in is made once on your game and kept while they work (it was made and put away over and over, a stutter each time), and what they dug in the last moment before a piece is put away isn't lost." + "\n" +
                "• The rivers' water is shared. Each game runs the water round its own player, and every second and a half it now sends the water it has changed from how the river runs (a dam backing it up, a ditch filled, a bed run dry), and how much of each river gets past it. A friend's dammed-up water is there on your game, drawn on the ground as it is, even far from you; the river below their dam is dry on your map too, and a river they've held back upstream comes into your water that much less. Walk over to their dam and the water's backed up as they left it. A friend who joins gets all of it." + "\n" +
                "• Still not shared exactly: dirt in flight and in a friend's bucket is drawn on your game from what their machine carries, not clod for clod; the ground it lands on is the same.",
            },
            new Post { date = "Update 88  ·  Nov 28, 2026", title = "Easy digging out in the country, gentler dumps",
                body =
                "• Digging out in the country is as easy as in the mine. The bucket's steel is meant to go into the ground (the ground is cut in front of it), and it did for the ground that was there when the machine started, but the country's dig ground is made round you as you go, after that, and the bucket struck it as solid: it couldn't go in, shoved the machine up off its tracks (by a quarter of a metre) and filled about half as well, anywhere away from the mine, by a river or not. Now every piece of ground made later lets the steel in too (the generated map's hills as well). On a timing run the 20 t fills a whole bucket in a field, on a river bank and at the water's stony edge, the same as in the mine, sitting flat on its tracks." + "\n" +
                "• Dumping is gentler. The load in a lifted bucket was held tight right up to one angle, and the steel went slick in the same moment, so the whole load dropped out together almost as fast as a free fall. Now it comes loose as you start to uncurl (a bucket swung round curled right in still holds it tight), and the steel gets slicker bit by bit as it tips, so the dirt starts sliding at the front and pours out over the lip: it starts earlier and takes longer, and lets go at about half the speed.",
            },
            new Post { date = "Update 87  ·  Nov 28, 2026", title = "Smooth falling clods, water and ground range",
                body =
                "• Falling dirt is smooth now. The clods were being drawn from a copy of where they were that came back from the graphics card a frame or two late and unevenly, while they only move 50 times a second: at 150+ frames a second a falling clod hung still for two or three frames then jumped (on a timing run it hung on 70 of every 100 frames), which looked like jittery slow motion. Each clod is now drawn moved on by its own speed to the moment the machines are drawn at, so it falls smoothly every frame. They always fell at the right speed underneath; now they look it." + "\n" +
                "• New in Options, Graphics: Running water out to (36, 60, 84 or 108 m from you: how far the river water is run for real, damming and filling ditches; past it the rivers are drawn as they normally run) and Dig-able ground out to (40 to 160 m: how far round you the landscape is the detailed ground you can dig). Further looks better at a distance; nearer gives more frames a second. They start at 60 m and 70 m, as before. Changing the water's range keeps any water you've changed.",
            },
            new Post { date = "Update 86  ·  Nov 28, 2026", title = "Faster frames, exhausts on every machine",
                body =
                "• Quicker drawing: the ground and everything solid was being drawn twice every frame (once just for its depth, a pass nothing in the game needs). That's gone: about a quarter less work for the graphics card and nearly half as many draws, a good 15 to 25 more frames a second on a laptop like the one it was timed on." + "\n" +
                "• By the rivers: the running water is worked out on another core of your processor alongside each frame, instead of in it (it was up to 5 ms a frame there). From 64 to about 128 frames a second by a river on the timing run." + "\n" +
                "• The map picture keeps itself up to date more gently while only the minimap is showing (it's still kept freshest with the big map open), and the on-screen readouts take about half the time to draw." + "\n" +
                "• The dug dirt's grains are drawn with their real size and place given, so they're only put into the shadows where they are." + "\n" +
                "• Every dozer, loader, skid steer, grader and truck has an exhaust now, like the excavators: a stack on the hood or the engine (two up the back of a semi's cab, a tailpipe under the pickup). A thin grey haze at idle; rev it or work it hard and the smoke comes faster, bigger and darker, with a black puff when you stab the throttle. The excavators' smoke follows the revs the same way.",
            },
            new Post { date = "Update 85  ·  Nov 28, 2026", title = "Land in acres, crown land, splashes",
                body =
                "• Smoother after a new map: the map picture (M) is drawn a little each frame instead of all at once, the grass round you comes in a bit at a time, and new dig ground out in the country is made far quicker. The lag log now says how long each of these takes." + "\n" +
                "• No more floating trees or rocks: they stand on the ground as it's drawn." + "\n" +
                "• No more gaps across the highway: it's one smooth strip round the bends." + "\n" +
                "• Digging out in the country (by a river, anywhere off the mine) is as easy as in the mine: the dozer, grader, loader and excavator were losing their cut every 28 m where one piece of ground meets the next." + "\n" +
                "• Steep faces are rock up close too, not dirt and grass, with broken rock and gravel when you dig into them. No grass under the water." + "\n" +
                "• Water splashes: walk or drive through a river or creek and rings spread out from you and drift off downstream; go fast and spray comes up; drop something in (or dump dirt in) and it splashes." + "\n" +
                "• Land for sale comes in all sizes, from half an acre to over twenty, priced by the acre by where it is (on the highway, by town, a creek through it, flat or rough). The phone lists them in acres." + "\n" +
                "• The signs say what's for sale: price, acres and lot number painted on them. Walk up to one and press E to buy it right there." + "\n" +
                "• Crown land: big pieces of the country belong to the Crown, with green signs round them. You can't buy them and you can't dig on them. They show purple on the map." + "\n" +
                "• A saved game's land moves over to the new lots (the one most over it), or you get your money back.",
            },
            new Post { date = "Update 84  ·  Nov 28, 2026", title = "Rivers that run",
                body =
                "• Rivers and creeks really flow now. Near you the water runs downhill over the ground as it actually is, and little flecks on top show which way it's going." + "\n" +
                "• Block a river (push dirt across it with a dozer, or dump loads in it) and it stops: the water backs up and rises behind the dam, spills round or over it if it gets high enough, and below the dam the river runs dry, right on down the map." + "\n" +
                "• Dig a ditch out from a river or creek, below the water, and the water runs into it. Dig a pond and fill it from the river." + "\n" +
                "• Water you've changed stays the way you left it when you go away, and it's in your save." + "\n" +
                "• River beds are stony: gravel and rocks under the water instead of grass, and gravel when you dig into them. The water's a little see-through, so you can see the bed in the shallows." + "\n" +
                "• New creeks run down from the mountains and hills, along the valleys, into the rivers.",
            },
            new Post { date = "Update 83  ·  Nov 28, 2026", title = "Bigger maps",
                body =
                "• Generated maps are much bigger: 1.8 km by 1.8 km, about four and a half times the old 1.2 by 0.6 km. The mine, the stores and the town sit in the middle." + "\n" +
                "• The highway runs the full length, north to south, with its power line and a bridge wherever it crosses a river." + "\n" +
                "• You get twice the rivers you pick (there's twice as much room for them), plus hills, cliffs and mountain ranges out toward the edges." + "\n" +
                "• The new land has trees, bushes and rocks as thick as round the start, grass all over, and it's all dig ground like the rest." + "\n" +
                "• There are about four times as many lots for sale, along the highway and out in the country." + "\n" +
                "• There's a new Size option when you make a world. The old 1.2 x 0.6 km size is still there, and worlds saved before this load at the size they were made.",
            },
            new Post { date = "Update 82  ·  Nov 28, 2026", title = "Dig anywhere",
                body =
                "• The whole map is dig ground now, not just the mine and the town. Out on the hills, in the valleys, along the highway: dig a ditch, a pond or a cut for a road, push it with a dozer, rut it with a truck." + "\n" +
                "• It's the same fine dirt as the mine (grass on top, topsoil, then clay, sand and gravel further down, the odd rock and bit of junk buried in it), and it looks exactly like the hills did until you dig it." + "\n" +
                "• It's made in squares round wherever you are as you go. A hole dug across the line between two of them is one hole: you can't see where one stops." + "\n" +
                "• What you dig stays dug. Drive away and come back and it's just as you left it; it's in your save, and friends see it." + "\n" +
                "• You can't dig under the roads, the highway, buildings, trees or rocks." + "\n" +
                "• Grains of dirt work out there too: dump a load in the country and it piles up like it does at the mine.",
            },
            new Post { date = "Update 81  ·  Nov 28, 2026", title = "Grass all over, no seams",
                body =
                "• Grass grows over the whole map now, as thick on the hills and out in the country as it is on the dig ground. It used to stop not far past the mine." + "\n" +
                "• No more line where the mine's dig ground or the town ground meets the hills: the edge sat a few centimetres off the hills' facets, with a brown strip and a shadow along it. They now meet exactly, grass to grass." + "\n" +
                "• No gaps along the edges of the dig ground either: every piece at its edge has a lip underneath, the same colour as the ground on top." + "\n" +
                "• The grass stays off the roads, the highway, the buildings, the rivers and steep rock.",
            },
            new Post { date = "Update 80  ·  Nov 28, 2026", title = "Clods stay in the bucket, loads stay in the truck",
                body =
                "• Dirt in the excavator's bucket no longer jitters about or spills out as you swing. A load that's settled in the bucket rides with it as one, round and back again, until you curl it out to dump." + "\n" +
                "• Other machines nearby (the thumb, a truck box) no longer shake a bucket's load loose." + "\n" +
                "• The 10 t dump truck keeps its load at speed: no more dirt going solid, falling out and turning back to clods. Driven flat out and braked hard it keeps it all, and it's all still there when you drive out of the dirt's range." + "\n" +
                "• The thumb grips rocks: close it on a rock against the bucket and it pinches and lifts it, even one still half in the ground (it pulls it out). It closes a little further onto a rock and takes slightly bigger ones." + "\n" +
                "• An excavator parked across a hill with its blade pushed down stays put. It used to turn slowly downhill round the blade.",
            },
            new Post { date = "Update 79  ·  Nov 27, 2026", title = "The shops move into town",
                body =
                "• The grey concrete yard with the gold buyer, the pumps and the dealer is gone. They're real buildings now, spread around Pine Hollow." + "\n" +
                "• Pine Hollow Fuel is where the road comes into town: a forecourt, a red and white canopy over two diesel pumps, a store behind, a bulk tank and a price sign." + "\n" +
                "• The gold buyer (Pine Hollow Assay & Gold Exchange) is a brick office at the south end of East Ave, with a counter, a scale, a safe and parking out front." + "\n" +
                "• The equipment dealer is a showroom with a service bay at the north end of East Ave. Machines you buy wait on its sales lot; the big ones are still delivered to the heavy yard by the claim." + "\n" +
                "• East Ave now runs on south and north to reach both shops. The whole town is the safe zone, and the map marks each shop." + "\n" +
                "• The landscape supply (gravel, sand, topsoil) has moved to the north end of West Ave, where it's easier to find. The block yard and the concrete plant stay on the south side." + "\n" +
                "• No more grass and dirt poking up through the roads, the walks and the lots: the town ground is kept just under the paving, and the road from the mine is paved where it comes into town.",
            },
            new Post { date = "Update 78  ·  Nov 27, 2026", title = "Generated maps, a highway, and land for sale",
                body =
                "• New worlds can be generated: turn on \"Generate the map\" when you start or host one, type a seed (or press Random) and set how hilly, how cliffy and how mountainous it is, and how many rivers (0 to 4). The same seed and settings always make the same map." + "\n" +
                "• Your starting claim with its gold, the stores, the road east and the town stay as they were; the country round them changes with the seed: rolling hills, terraced cliffs, mountain ranges toward the edges, rivers in carved channels." + "\n" +
                "• Every generated map has a main highway north to south past the start area, never steeper than 7 %, with a bridge wherever it crosses a river and a power line of wooden poles along it." + "\n" +
                "• Land for sale: red For Sale signs on lots along the highway and out in the country, on the map too. The phone's new Property tab lists them with size, price, highway frontage and creeks. Buy one and orange stakes mark its corners." + "\n" +
                "• What you do with your land puts its value up: a road in from the highway (+35 %; drive a dozer or the grader in with the blade on the ground), power (+30 %; the power truck to run poles in is coming) and a house (the most)." + "\n" +
                "• Generated maps save and load, and friends who join get the same map and see who owns what.",
            },
            new Post { date = "Update 77  ·  Nov 27, 2026", title = "Trucks with suspension, machines that don't get stuck, steel tracks",
                body =
                "• Dump trucks and the 3/4-ton have real suspension travel now: softer springs that settle as you load them, so the wheels stay on the ground over bumps." + "\n" +
                "• The trucks get heavier as you load them and drive all wheels with the diffs locked at a crawl, with traction control, so they back up loose dirt ramps loaded or empty." + "\n" +
                "• Excavators and dozers no longer dig themselves in on a freshly dozed road: a track sinks a few centimetres into fresh fill and then the dirt under it holds." + "\n" +
                "• The cab screen moves to the left of the boom in the excavators, so the arm doesn't block it when the boom is up." + "\n" +
                "• The ground pushes back: stabbing the bucket straight down hardly cuts, and the bucket only scoops when its edge is in the dirt. Dragging it curled up across the ground no longer fills it." + "\n" +
                "• The dirt in a swinging bucket moves with the bucket instead of jittering, less of it spills on the swing, and it falls out as soon as you dump instead of clinging to the side." + "\n" +
                "• Pulling the bucket out of a hole or trench no longer throws the dirt out over the machine." + "\n" +
                "• The tracks on every machine are silver-grey steel." + "\n" +
                "• The lowboys look like real heavy-haul RGN trailers: a road-width neck and rear deck, the well planked out on outriggers so the big machines still fit, the rear deck riding above the tyres on hung axles with air bags, and on the 95 t four axles plus a hinged flip axle behind instead of the odd extra wheels." + "\n" +
                "• The old base-builder pads, ramps, walls and demo base are gone from the map.",
            },
            new Post { date = "Update 76  ·  Nov 27, 2026", title = "A new look for the menus",
                body =
                "• The main menu is a rail down the left: DOWN AND DIRTY at the top, Single Player in green, then Multiplayer, Options, Dev Blog and Quit. Point at one and it lights up with an amber bar. The machines working behind get the rest of the screen." + "\n" +
                "• Multiplayer is one window in two columns. On the left, name and host a new world, or host a saved one: each is a card with when it was saved and its cash (Delete still asks again). On the right, Steam's status and your friends online, with a light by each and Join / Invite buttons." + "\n" +
                "• Single Player and the Dev Blog got the same windows." + "\n" +
                "• Options: GAME / AUDIO / GRAPHICS / CONTROLS tabs, the settings in groups, switches instead of tick boxes, slim sliders with their numbers on the right, and the excavator's Realistic / Simplified choice as one control. The pause menu and the key bindings look the same." + "\n" +
                "• Esc goes back everywhere, and so does the X at the top right. In the menus the \"what to test\" list sits on the right.",
            },
            new Post { date = "Update 75  ·  Nov 27, 2026", title = "No more BUCKET FULL",
                body =
                "• The bucket bar and its BUCKET FULL message are gone from the excavators and loaders. A bucket is full when it's heaped up and the dirt spills over the sides, so keep digging until it overflows and judge it by eye." + "\n" +
                "• The excavator still puts up a warning bar when you're digging so hard the ground lifts the machine." + "\n" +
                "• Trucks, the dozer, the grader and the mixer keep their bars.",
            },
            new Post { date = "Update 74  ·  Nov 27, 2026", title = "The grain dirt looks like clods",
                body =
                "• The grains are drawn as lumpy clods in the dig site's own dirt, sand, clay and gravel, instead of small flat chips. Sizes are mixed, with a big chunk here and there, so a bucketful looks like a scoop of dug dirt." + "\n" +
                "• It's only the look: the bucket still cuts into the ground and scoops the dirt up as it did, the heaps still slide and settle, and nothing jumps into the bucket.",
            },
            new Post { date = "Update 73  ·  Nov 26, 2026", title = "Grains stay grains in the trucks, every truck has a tailgate, and a screen in every cab",
                body =
                "• Dirt poured into a truck stays grains: it heaps in the box, rides along and settles there instead of turning into clods." + "\n" +
                "• Tipping the box: the load grips the steel until the box is steep enough (about 30 degrees), then breaks loose all at once. It slides down the floor gathering speed, pushes the tailgate open and shoots out of the back. A load only in the front of the box slides the whole length and goes out just as fast. The old clods rolling slowly to the back and vanishing at the tailgate are gone." + "\n" +
                "• Every truck has a working tailgate: the 25 t and 50 t articulated haulers got one, hung from a beam on brackets above the back of the box. It lifts up clear as the box tips, and their boxes now tip to 70 degrees like the real ones, so the scow body empties over its raised tail lip." + "\n" +
                "• Drive a loaded truck away from where the grains are and its load rides as a heap. Tip it back on a dig site and it's grains again. (Tipping it off a dig site still pours the dirt the old way.)" + "\n" +
                "• The 150 t shovel is much smoother on grains, both digging and dumping a full bucket. The grains no longer jump and jitter on the way down (a grain's neighbours were being lifted with it), and drawing them takes a quarter of the time it did." + "\n" +
                "• Fixed: grains floating on top of the bucket (the steel's skin was too thick). The dirt is less sticky too." + "\n" +
                "• The screen in every cab works. Press Tab (on a controller, hold R3) and your driver looks down at it while the view closes in. Use the mouse pointer (click, or scroll on a line), or W/S A/D and Q/E, or the D-pad and LB/RB. Tab, Backspace, right-click or B looks back up." + "\n" +
                "• Stats page: the engine (running, its revs), coolant temp, engine oil temp, hydraulic oil temp, hydraulic load, fuel and engine hours. The temperatures warm up as you run: the coolant sits in the mid-80s, the oil a little hotter, and the hydraulic oil climbs with how hard you push. Switched off, they cool. The hours count while the engine runs and are kept in your save. A machine that was already on the map has some hours on it; one you buy is new." + "\n" +
                "• Sensitivity page: how quick each of the machine's functions is. On an excavator that's swing, boom, stick and bucket; on a dozer the blade; on a loader the arms and bucket; on a grader the blade; on a truck the steering and dump box. Mouse look is on every machine." + "\n" +
                "• Mode page: the work mode (Eco is a little slower on less fuel, Power a little quicker on more), the excavator's control style, a dump truck's tailgate chains, and the rear camera on or off." + "\n" +
                "• Driving in the cab view, the screen shows the rear camera (what's behind you, mirrored like a real one) with the coolant, hydraulic temp and hours along the bottom." + "\n" +
                "• In a game with a friend the dirt is still the old clods.",
            },
            new Post { date = "Update 72  ·  Nov 26, 2026", title = "Grain dirt is the dirt now, and the excavator sounds, smokes and works like Groundbreak's",
                body =
                "• Grain dirt is no longer a test you turn on: it's how the excavators dig now, and the setting is gone. (In a game with a friend in it the excavators still dig the old way for now; a multiplayer world you're alone in gets the grains.)" + "\n" +
                "• Fixed: grains getting stuck in the bucket. A clump wedged between the side plates could hang in a tipped bucket; tipped to dump, the steel is slicker and the dirt in it lets go of itself, so it all pours out." + "\n" +
                "• Fixed: grains near the machine never turning back into ground. Anything within the excavator's reach was kept awake and couldn't settle, so a heap you poured beside you stayed loose grains for as long as you sat there. Now only grains in the bucket or right against moving steel stay loose; the rest of the heap settles as it lands." + "\n" +
                "• The excavators sound like Groundbreak's now: the diesel note is made as it runs (the firing of its cylinders, the rumble, the turbo's whistle), the revs drop and the note grows when you load it, the hydraulics whine higher the harder they push, and the relief valve squeals when a ram is stalled against the ground or at the end of its travel." + "\n" +
                "• Exhaust smoke: a thin grey haze from the stack at idle, puffing faster, bigger and black under a hard dig, rising and drifting off on the breeze." + "\n" +
                "• Digging pushes back: the rams only have so much power, so a deep bite into hard ground slows the stick and the bucket right down (and the boom and swing a little) while the engine lugs and the relief valve blows. Take a thinner bite and it goes faster." + "\n" +
                "• The excavators got Groundbreak's details too: carrier rollers on the tracks, a stack with a lip, an air pre-cleaner, louvres and a grille on the hood, red reflectors, the fuel tank and filler, a handrail, mirror, roof guard bars and a wiper.",
            },
            new Post { date = "Update 71  ·  Nov 26, 2026", title = "Grain dirt (test): Nakusp Logging's dirt for the excavators",
                body =
                "• New, to try out: grain dirt. Turn it on in Settings, Game (\"Grain dirt for the excavators\"). Every lump of dirt an excavator digs is then its own grain, about the size of a fist, and the graphics card works them all out together the way Nakusp Logging's dirt does: they pile, slide, roll down the heap and hold their slope, and they push on each other and on the steel." + "\n" +
                "• The bucket is real steel to them, built from the plates it's drawn with: the floor, the curve round the heel, the back, the side plates, the cutting edge and the teeth. What the teeth cut turns into grains right where it was. Curl the bucket in to keep them, and lift: lifted with the mouth still facing down, the load drops out. Tip it out and it pours, down to the last few." + "\n" +
                "• Poured on the ground the heap settles and turns back into ground (with its gold), holding the shape it fell in. Poured over a truck's bed or the wash plant's hopper it goes in as their load, gold and all." + "\n" +
                "• The other machines' steel pushes the grains too: a dozer's blade, a loader's bucket and an excavator's arm and stick shove fresh grains along instead of passing through them (they still cut and push the ground the usual way). Saving turns the grains lying about back into ground first, and a bucket keeps its load in the save." + "\n" +
                "• Single player only for now (in a game with friends the excavators dig the usual way). Off, everything is as it was.",
            },
            new Post { date = "Update 70  ·  Nov 25, 2026", title = "Dug dirt rides into the bucket instead of jumping in",
                body =
                "• Fixed: dirt the bucket digs doesn't jump into it any more. The teeth used to cut the dirt into clods that started out already inside the mouth, so they were in the bucket the very next moment. Now the cut dirt starts at the cutting edge, about as still as the ground held it, and the bucket slides on in under it: the clods ride up over the lip plate (they can't drop through it or roll off past the side plates) and are only in the bucket once they're really inside, the way a rock goes in." + "\n" +
                "• While you're pushing into the dirt, the ground ahead holds what's on the lip from sliding back off. Lift out without curling and what's still on the lip can fall off." + "\n" +
                "• The bucket's shove (the heap it pushes along in front when it's full) leaves the clods riding in on its lip alone, so they go in instead of being pushed away in front of it.",
            },
            new Post { date = "Update 69  ·  Nov 25, 2026", title = "Trees you can knock down, a thumb for the excavators, rocks and trees in multiplayer, and Alt+F4 keeps your world",
                body =
                "• The trees through the dig field and on the hills round it can be knocked down now. Their roots hold them: push on one with a blade, a bucket or the arm and it bends and springs back; push harder and the roots start to tear, it leans over and stays leaning, and past about 9 degrees it goes over, pivoting on its foot as the root plate rips up the ground. Push high up the trunk and it goes over easier. Small machines can shift small trees; the big ones need a big machine." + "\n" +
                "• Its branches are their own pieces: they bend when it lands, and the ones that hit hardest snap off and lie where they fall. Down, a tree is a log you can push and drag about. It dents the dig field's ground where it lands and ploughs a furrow where it's dragged. Dig the ground out from under a tree and it falls into the hole." + "\n" +
                "• Saves keep the trees you've knocked down, lying where they fell." + "\n" +
                "• The 20 t, 50 t, 70 t and 90 t excavators have a hydraulic thumb now: a toothed jaw on the bucket's pin that folds up under the stick, out of the way, and swings down to close on the bucket. Q and E move it (LB and RB on a controller), the keys the 5 t's blade uses. Bring the thumb down, get the bucket round a rock or a fallen tree, and curl: the bucket and the thumb pinch it between them and hold it, and it goes where the arm goes (lifted, swung, carried) until you open either one. The thumb and the bucket meet but don't pass through each other, or through what they hold. Folded up, the bucket digs as it always did." + "\n" +
                "• A bucket down in the ground can't be swung sideways as if it were in the air any more: the dirt beside it has to be shoved out of the way and the swing hasn't the power, so it creeps (and the hydraulics groan) until you lift the bucket out or dig it free." + "\n" +
                "• Fixed: clods shooting out across the ground when you swung the bucket through dirt. Steel that moved a long way between two frames read as moving tens of metres a second, and fired the clods it touched off that fast. Clods are shoved along no faster than the steel can really move now." + "\n" +
                "• Multiplayer: rocks and trees are the same on everyone's game now. A rock or a fallen tree is run by the game of whoever moved it last (dug it out, dumped it, knocked it over, or drove a machine up to it while it lay still), and everyone else sees it move where it goes. A tree a friend is pushing leans on your screen too, and the ground it tears up comes across like any dig. A friend joining gets the host's rocks and trees, the knocked-down ones lying where they lie. (A rock a friend dug out no longer comes out of the ground a second time when you dig in the same spot.)" + "\n" +
                "• Fixed: the spike of dirt that stood up for a moment while digging (you could see it behind the main menu, where the dozer pushes dirt to the 20 t). A machine's body dragging through a deep heap, with lots of clods about already, put the whole column of dirt it shoved into one square ahead of it, up to a couple of metres tall. It goes down spread out now." + "\n" +
                "• Fixed: another spike of dirt behind the main menu, where the dozer pushes its berm up: a pile of clods in front of the blade all sinking into the ground in the same moment went one after another into the one small square under them and stood it up a metre or more. Clods landing together on one spot pour off into the lowest ground beside it now, the way a pile does." + "\n" +
                "• Fixed: closing the game with Alt+F4 (or the window's X) while hosting a multiplayer world saved it as a single player world, so it went missing from the Multiplayer list. It saves as the world it is now, before the game shuts down, and saving over a world keeps the last copy as a backup (a .bak file next to it in the save folder)." },
            new Post { date = "Update 68  ·  Nov 25, 2026", title = "Rocks and boulders you really scoop up and balance",
                body =
                "• Loose rocks and boulders lie about the dig field and the land round it now: about 80 of them, from stones you can roll into a 20 t's bucket to boulders 3 m across that only a dozer will shift. They're bedded in where they lie and stay put until something knocks them." + "\n" +
                "• A rock doesn't snap into the bucket any more. The bucket is steel you can lay a rock in: drag it in under a rock and curl, and the cutting edge wedges under it so it rolls in over the lip. It rides there only as long as friction holds it. Keep the bucket level and swing smoothly and it stays; tip it past about 30 degrees, or swing hard, and it slides out. A rock too big to fit can be balanced on top. Open the bucket and it tips out, into a truck bed or onto the ground." + "\n" +
                "• Dirt piled in front of a full bucket shoves a rock along the ground ahead of it, the way a blade would, so scoop the rock up while the bucket still has room." },
            new Post { date = "Update 67  ·  Nov 25, 2026", title = "Dirt you really scoop up, and no field of spikes",
                body =
                "• Digging with an excavator, the dirt you cut used to appear inside the bucket. Now the cutting edge shaves it off onto the lip as clods, and only the clods that ride in over the edge as the mouth comes on through end up in the bucket. Curl too early, lift away, or dig with the mouth facing down and they're left behind on the ground, and you can go back and scoop them up again." + "\n" +
                "• Dirt the bucket shoves aside or heaps up beside it isn't counted as in the bucket any more: only clods that really get inside the bucket count. Pressing down on loose dirt still puts nothing in." + "\n" +
                "• A big clod sinking into the ground used to put all its dirt into the one small square under it, which could stand the ground up in a field of thin spikes (by the 150 t's dump heap most of all) that only slumped back a minute later. It spreads over the clod's whole footprint now. There's also a lot more room for clods from the big buckets before they get bigger." },
            new Post { date = "Update 66  ·  Nov 24, 2026", title = "4x4 that climbs, wheels and tracks that spin, no dirt spikes",
                body =
                "• The 4x4 pickup lost almost all its drive on a freshly dozed road: every time a tyre bounced off the lumpy fill for a moment, the open diffs cut both axles to about an eighth of their pull, so it bogged down on a gentle hill. The diffs now go by how hard each tyre has been pressed down over the last moment, so a bounce doesn't cut the drive, and the 3/4-ton has the extra pull of first gear at a crawl. Empty, it drives up a dozed loose road in 4-high; 4-low is for towing and the really steep stuff." + "\n" +
                "• Stuck, the wheels spin now: floored against a bank it can't climb, a truck's tyres spin in the loose dirt (about as fast as first gear lets them) instead of standing still. A dozer or excavator bogged down pushing more than its tracks can grip spins its tracks too." + "\n" +
                "• Pulling an excavator bucket in towards you through dirt could stand the ground up in tall spikes: dirt the bucket couldn't take, or shoved out of the way, went straight onto the ground beside the steel, again and again in the same spot. It comes off as clods now, and the bucket shoves them along in front of it like a little blade." + "\n" +
                "• Tipping out a big bucket (the 150 t shovel most of all), the clods got smaller as they left the bucket and some changed colour, grey rock turning into sand or clay. Each clod in the bucket now carries on as the same clod as it falls: as big, and the same colour." },
            new Post { date = "Update 65  ·  Nov 24, 2026", title = "Twice the clods, quicker, and buckets that don't fill by themselves",
                body =
                "• Twice as many clods: a big push can have 3000 clods going instead of 1500, so a heap stays fine-grained for longer before the clods start getting bigger. Clods bumping into each other in a heap now runs as compiled native code (the same steps in the same order, so heaps behave the same), about three times quicker: a big dozer push with 3000 clods runs faster than one with 1500 did before." + "\n" +
                "• Pressing a big excavator's bucket down into loose dirt with the machine's weight on it could fill the bucket in a moment without really digging: a nudge of the stick took everything above the whole bucket at once. Now only what the mouth actually slices through as it moves goes in; the rest heaps up in front of it. Pressing down on its own puts nothing in the bucket." },
            new Post { date = "Update 64  ·  Nov 24, 2026", title = "No more hitch every second",
                body =
                "• The little hitch about once a second, even just walking about, was the \"What to test\" list on the screen: every time the screen was drawn (a few times a frame) it looked up every test in the list again and measured every line, which made about a third of a megabyte of throwaway memory a frame, and the game stopped to clear it up more than once a second. It works it out once now, and again only when you tick one off. Ten times less throwaway memory, the clean-ups are rare, and the frame rate standing about went from about 60 to about 140 on the same computer." },
            new Post { date = "Update 63  ·  Nov 24, 2026", title = "Dozing: it stays clods, and clods grip a side hill",
                body =
                "• Pushing a big heap with a dozer, the ground in front of the clods could rise up by itself: once there were a lot of clods out, the blade put the rest of what it cut straight onto the ground. Now the clods just get fewer and bigger as the count climbs, and at the limit the cut dirt joins the clods beside it, so everything you push moves as clods." + "\n" +
                "• Clods that spill off the end of the blade (down a side hill while you cut a road) don't skate on as if the blade still had them: they land with a thud, dig into the dirt and stop about where they fall, so the low side builds up under your blade instead of the dirt running metres down the hill." },
            new Post { date = "Update 62  ·  Nov 24, 2026", title = "Graphics levels that really change, and clean bites",
                body =
                "• The graphics quality levels didn't really change anything: Very Low drew exactly the same as Ultra. Now each level does. Lower levels draw the world at fewer pixels (the menus stay sharp), with shorter and softer shadows, and they turn off the dearest effects (shaded corners, fog light shafts, clouds). On a laptop, try Medium or Low for a big jump in frame rate." + "\n" +
                "• A big excavator bucket (the 50 t most of all) could leave thin stumps of ground standing between its teeth where it first bit in, up to a metre tall. The dirt between the teeth breaks out with them now, so a bite comes out clean." + "\n" +
                "• On a slow frame a bucket's teeth could jump past ground in one step and not cut it. They cut everything they pass through now, however fast the game is running." },
            new Post { date = "Update 61  ·  Nov 24, 2026", title = "Even tailgate strip on a slow frame",
                body =
                "• A cracked tailgate pours in small clods however fast or slow the game is running. On a slow frame it used to drop fewer, bigger clods, which left gaps in the strip; now it drops more of the small ones, so the strip comes out just as even." },
            new Post { date = "Update 60  ·  Nov 24, 2026", title = "Parked trucks hold their ground, and fixes",
                body =
                "• A parked truck with nobody in it holds the ground under its wheels, like a concrete block does. Dirt piled or poured round it banks up against the tyres instead of creeping in under them and lifting the truck up on top of the pile. Backfill round a parked truck and it really gets buried; dig one side clear and it can drive out. When you drive off, the ground is just ground again." + "\n" +
                "• A truck bought or dropped into the dig field could be frozen as \"buried\" for no reason: it was measured while it was still falling in, with its wheels hanging down. Machines now check where their wheels really stand each time." + "\n" +
                "• A cracked tailgate lays its gravel along the stretch the truck covered, not in one spot a frame, so the strip stays even when the game's running slow." + "\n" +
                "• Reposition looks for level ground first, and makes room for a trailer on the hitch." + "\n" +
                "• Behind the scenes: several of the game's own checks were fixed so they test the right thing (where a bucket's load really comes out, a dozer pushing a block with its blade at the block's face, big machines set down in their travel pose)." },
            new Post { date = "Update 59  ·  Nov 24, 2026", title = "Smooth dirt in and out of buckets, swell and wet ground",
                body =
                "• Dirt going into and out of buckets, beds and blades is smooth now. A clod tipped out of a bucket or a bed starts where that bit of dirt really was and at the speed it was going, instead of all of it appearing at one pour point. A clod landing in a bed carries on from where it landed. Clods cut by a dozer blade start at the blade's own speed (they used to jump up to a metre off the face)." + "\n" +
                "• Clods don't pop into the ground when they land any more: each one sinks in over a fraction of a second, so the ground grows smoothly under a dump instead of in steps." + "\n" +
                "• A bucket or bed pours by what's in it: sticky clay hangs on to a steeper tip than dry sand, and a quick jolt doesn't let it go, you have to hold the tip a moment." + "\n" +
                "• Swell: dirt dug out of the ground takes up more room loose than it did in the bank (sand a little, clay about a third more). A truck fills up sooner by the same amount of digging; packing it down brings it back." + "\n" +
                "• Wet ground: dig deeper than about 3 m and the hole seeps. Wet walls give way sooner and lean back further, wet dirt stands at a flatter slope, and wet ground grips less. It dries out slowly once it's above the water again (wet ground isn't kept in saves yet)." + "\n" +
                "• Cutting with a blade takes what the soil takes: clay about three times the pull of sand." + "\n" +
                "• Heaps settle to the same shape with less work: a slope that has come to rest is left alone until it's a little past its angle." + "\n" +
                "• Fixes from Update 57: tracked machines parked on a steep ramp slid down it after being dropped onto it, and a dozer cutting with its blade down stalled against its heap and bounced. Grip now counts the machines' full weight, and a heap you're stopped against still pushes back. And with that extra grip a dozer could shove a two-block wall apart: a block snapped in against a set-down one now locks both of them." },
            new Post { date = "Update 58  ·  Nov 23, 2026", title = "No more slow-motion hitches on foot",
                body =
                "• On foot, any frame slower than a 30th of a second used to move you less than it should: for that moment you went into slow motion, then back to speed. With the odd slow frame that felt like the game slowing down and speeding up, worst jumping and strafing. Now a slow frame is moved in small steps and you keep your real speed." + "\n" +
                "• The lag log in Player.log now also times each slow frame part by part (physics, the game's code, drawing, the graphics card) and notes the screen size, quality, vsync and whether the laptop's on battery." },
            new Post { date = "Update 57  ·  Nov 23, 2026", title = "Real pull and grip",
                body =
                "• The machines that drive on tracks or big tyres (dozers, excavators, the loader, the grader and the semis) now push only as hard as their engine and the ground let them. Lots of pull at a crawl, less flat out, and never more than the ground grips.\n" +
                "• A full blade is a real weight to shove: a dozer pushing a big heap slows right down instead of going a set fraction slower, and cutting hard ground takes pull too.\n" +
                "• Ground matters: firm dry earth grips tracks best, gravel and sand less, loose fill less again, and steel tracks on concrete least. A slope that's too steep for the ground stops a dozer now (it used to drive straight up anything).\n" +
                "• A semi with a heavy load on the lowboy pulls away a lot slower than an empty one.\n" +
                "• Truck tyres grip less and drag more in loose fill and sand; packed-down ground grips again.\n" +
                "• Figures are the usual earthmoving handbook ones for traction and rolling resistance." },
            new Post { date = "Update 56  ·  Nov 23, 2026", title = "Standing on a ledge, a lighter map, and a lag log",
                body =
                "• A truck with a tyre half over a ledge now really stands on the half that's still on it: the wheel grips and holds there, and the tyre is drawn sitting on the edge instead of hanging down past it. Driving slowly along the edge of the wash plant deck, a haul truck stays up.\n" +
                "• The map was redrawing the whole world in the background every frame, even with the map shut. Now it keeps the dig grounds (the part that changes) up to date and goes over the rest slowly: about 1.5 ms less work every frame.\n" +
                "• Stutters are written to the game's log now: every frame slower than 50 ms gets a line saying what the game was doing (ground redrawn, physics, a memory clean-up, network), and every 30 seconds a frame-rate summary. If a save is laggy, play it for a few minutes and that log shows why." },
            new Post { date = "Update 55  ·  Nov 22, 2026", title = "Tyres that hold a ledge, and fuel you brought",
                body =
                "• Truck tyres are solid now: with half a tyre (or more) still on a ledge, like the side of the wash plant's deck, the truck stays up on it instead of dropping off the edge. Before, a wheel only felt the ground right under the middle of the tyre. All the trucks: pickups, dump trucks and the 25 and 50 t haulers.\n" +
                "• The wash plant's generator is filled from a tidy tank or a fuel trailer brought up to the plant, and it's free: you already paid for that diesel at the pump. With no tank in reach of the plant, the refill button tells you to bring one." },
            new Post { date = "Update 54  ·  Nov 22, 2026", title = "A green hook, and blocks that need a footing",
                body =
                "• With the excavator's chain down, the block the hook will take turns green, so you can see which one you'll get before you press the chain key. With a stack, that's the top one.\n" +
                "• Blocks only snap in where there's something under them: beside a block up on the second course, past the end of the course below, it won't snap any more (it used to, and then fell off). On the ground or on another block it snaps in as before.\n" +
                "• Hooking a block that's chained down on a trailer or a truck takes its tie-down chains off by itself: no getting out of the cab to unchain it first.\n" +
                "• A block that isn't snapped against another block is loose: a dozer, a truck or a bucket can shove it, and a bucket can pick it up. Only blocks snapped into a wall (beside or on top of another) hold fast, and if you lift its neighbours away, a block goes loose again." },
            new Post { date = "Update 53  ·  Nov 22, 2026", title = "Dirt that stays where you drop it",
                body =
                "• Dirt out of a bucket lands like dirt: dropped from half a metre or more, a clod goes into the ground right where it hits instead of bouncing and rolling off. A bucketful let go 3 m up is all in the ground about a second later.\n" +
                "• Dumped on a slope or the side of a heap, the clods don't roll away down it any more (about half as far as before): your pile stays where you put it instead of running into whatever is below." },
            new Post { date = "Update 52  ·  Nov 22, 2026", title = "Steam overlay, a cleaner trench, firmer steering",
                body =
                "• Shift+Tab opens the Steam overlay. Steam only puts its overlay into games it starts itself, so add the game to Steam once (Games > Add a Non-Steam Game to My Library, pick Down and Dirty) and start it from there. Started from its folder, Shift+Tab tells you this instead of doing nothing.\n" +
                "• Cab glass is plain glass now: a faint grey tint instead of blue.\n" +
                "• Excavators: a full bucket pulled in through the dirt drags the heap in front of it towards you (pushed out, away), and the arm slows and works hard against it. It no longer dumps the spill off its back into the ditch you just dug, so pulling a full bucket in on the 20, 50 or 90 t keeps your trench clean.\n" +
                "• Settings > Game > Excavator controls: a sensitivity slider for each function (swing, boom, stick, bucket), so you can have a slow, fine swing and a quick curl. Mouse look sensitivity is in Settings > Game > Mouse.\n" +
                "• Articulated haulers and wheel loaders: when they steer, the front frame's hit box, its wheels and its tyre tracks swing with the model instead of staying straight.\n" +
                "• Trucks turn in better: the steering winds on over a moment instead of snapping to full lock, keeps more lock at speed, and the front tyres bite harder as the speed comes up (the rears a little too, so the tail doesn't swing). Pushed hard they still slide. The concrete truck drives the same way.\n" +
                "• A truck's, trailer's or machine's body hitting a clump of dirt (a bumper in a dip, a belly on a hump) shoves the dirt aside and keeps going, within reason, instead of stopping dead. Loose dirt goes easily; it only shaves a little off unbroken ground, so a real bank still stops you.\n" +
                "• Sat in a machine, your palms are right on the joysticks and the wheel, and the balls of your feet on the pedals (the hands used to stop short and the heels sat on the pedals)." },
            new Post { date = "Update 51  ·  Nov 22, 2026", title = "Text chat, and solid wheels",
                body =
                "• Multiplayer text chat: press T, type, Enter to send, Esc to close. Everyone in the game sees it with your name; lines fade after a while and all come back when you open the box. In the dozer, loader and grader T already does something, so there Enter opens chat. The key can be changed in Controls (Multiplayer).\n" +
                "• While the chat box is open your typing doesn't drive anything.\n" +
                "• The wheel loaders (6, 15 and 30 t) and the dump trucks (5 and 10 t, and the 25 and 50 t articulated haulers) had see-through tyres, half-moon rims and missing cab and bonnet panels: those faces were built inside-out. They're solid from every side now." },
            new Post { date = "Update 50  ·  Nov 22, 2026", title = "Locked blocks, a controller column, quieter labels",
                body =
                "• A block with another block on top of it can't be hooked till the top one's lifted off. With the hook hanging low by the bottom block's loop, it takes the top one. Press the chain key by a covered block and it tells you.\n" +
                "• Blocks you put in their place (snapped into a wall, or set down with land level) are locked: a machine bumping them doesn't move them, only the chain. A block just dropped isn't: the bucket, a blade or a truck shoves it about.\n" +
                "• Snapping a block in while it swings no longer knocks the one below out of line: it's locked in exactly on its spot the instant it snaps, before anything can nudge it.\n" +
                "• House site: the pad's level marks no longer sit over the footings. Patches at the edge of the pad are drawn only where they're clear of the trench.\n" +
                "• Settings > Game > Labels: an opacity slider for players' name tags and the house site's label. Both also get smaller the further away they are.\n" +
                "• Settings > Controls: a controller column next to the keys. Click it, then press any button, trigger, D-pad direction or stick push to bind it (Delete clears it). The chain keys can go on the D-pad if you like.\n" +
                "• Dozer: \"Dirt in front of the blade\" only counts dirt standing up against the blade. Driving over deep loose fill with the blade up no longer reads it as a full blade.\n" +
                "• What to test: an item you tick off is gone for good, through saves and new updates. \"Undo last tick\" puts back a slip of the mouse." },
            new Post { date = "Update 49  ·  Nov 22, 2026", title = "Saves keep your blocks and your arm up",
                body =
                "• Loading a save put every block back loose: the physics nudged them about and each one pressed itself into the dirt again, so a straight wall came back crooked. Now a block you set down comes back exactly where it was, locked in, every time you load.\n" +
                "• A machine left with its arm, blade or dump box up is still that way when you load the save (excavators, loaders, dozers, graders and the dump pickup's box).\n" +
                "• Blocks on a trailer count as its load. The semi's panel shows how many tonnes are on and how many are free, and the trailer shows what it's carrying, chained down or not yet.\n" +
                "• A block snapped onto a wall over bumpy dirt sits at the wall block's height: lumps under it are cut down as well as hollows filled in (up to about 45 cm)." },
            new Post { date = "Update 48  ·  Nov 22, 2026", title = "Blocks stay put, walls hold, the cab tilts with you",
                body =
                "• House site: a square of the pad that's too high is marked orange now, so the \"0.7 too high\" in the label shows you where. Footings still to dig are orange too (they used to show blue, which means fill). Near the site the label spells it out: orange dig down, blue fill, green done.\n" +
                "• A block that's set down only moves if you chain it and lift it again. Knocking it with the bucket, the blade or a truck doesn't shove it out of line any more.\n" +
                "• A block snapped onto the end of a wall where the dirt is a little lower than the block it's going against gets dirt topped up under it so it sits level with the wall (up to about 45 cm; any lower and it's set down as it falls).\n" +
                "• Block walls hold back the dirt properly at the bottom: a block on loose or lumpy dirt now takes hold of the ground, so dirt that settles against the bottom course stays behind the wall instead of leaking out under it.\n" +
                "• In the cab, the view tilts with the machine. Turned round on a slope you're still looking out of the windscreen, not at the roof or the floor." },
            new Post { date = "Update 47  ·  Nov 22, 2026", title = "Blocks bed in on bumpy dirt",
                body =
                "• A block set down level on the dirt field used to sit on the highest lump under it, rock over and roll off. Now the dirt under it is levelled into a flat bed first (the high spots cut down into the low ones, nothing gained or lost), and the block sits square on it and is locked in straight away.\n" +
                "• A block snapped into a wall on the dirt gets the same: a flat bed at the height of the block it's going against, so the wall stays level along bumpy ground.\n" +
                "• On a concrete pad, a trailer deck or a road nothing changes: they're flat already." },
            new Post { date = "Update 46  ·  Nov 22, 2026", title = "Blocks land level, and every chain key on screen",
                body =
                "• Land level: with a block on the excavator's chain, press / (by default) to switch it on or off. On (it starts on), a block you let go away from any wall is set down upright and flat right under where it hangs, still turned the way you turned it, on the highest point under it (dirt, a trailer deck or other blocks). A blue outline shows where it'll land; by a wall the outline is green and it snaps into the wall as before.\n" +
                "• The excavator's panel in the bottom left now lists all the chain keys: the chain down / hook / let go, longer and shorter, and with a block on the hook, turning it and land level (and whether it's on). The panel grows to fit when there are more lines." },
            new Post { date = "Update 45  ·  Nov 21, 2026", title = "Blocks snap together for real",
                body =
                "• Concrete blocks snap into a wall when you let them go off the chain while they're still hanging in the air. Before, a block only snapped if you'd lowered it right down next to another one first, so most of the time it just dropped where it was.\n" +
                "• Let a block go hanging over another block and it drops onto the top of it (or across the joint between two, like brickwork); beside one and it goes end to end or side by side, face to face. It can be hanging up to 2.5 m above the spot and up to about 1.3 m off to the side.\n" +
                "• While a block hangs on the chain near a wall, a see-through green block shows exactly where it'll go when you let go. Move the arm or turn the block (, and .) until the green block is where you want it, then unhook.\n" +
                "• The first block of a wall can sit a little crooked on bumpy dirt and the rest still line up off it." },
            new Post { date = "Update 44  ·  Nov 21, 2026", title = "The house tab is back on the phone",
                body =
                "• The phone's Build a house and Clean up tabs were hidden behind the messages on the Messages and Jobs pages, so you couldn't find them. They now sit in a row along the top next to Messages and Jobs, on every page." },
            new Post { date = "Update 43  ·  Nov 21, 2026", title = "Not buried when it isn't",
                body =
                "• A machine that had dirt round it once stayed \"buried\" until almost all the dirt all the way round was gone, so a truck you'd dug out on one side, or backed up to a bank, still wouldn't let you reposition it or call a tow. Now a machine only counts as buried with dirt banked up against every side, and digging one side clear (down to its wheels or tracks) frees it.\n" +
                "• When it really is buried, the greyed-out Reposition and Tow say how deep the dirt round it is." },
            new Post { date = "Update 42  ·  Nov 21, 2026", title = "Block walls that snap together, and a drive-through block yard",
                body =
                "• Concrete blocks now build a proper wall. Set the first one down where you want the wall, and every block you let go off the excavator's chain near it squares up to it and slides into place: on the end of it, beside it, or on top across the joint like brickwork. Let one go away from the others and it stays where you put it, as the start of a new wall.\n" +
                "• Turn a block while it hangs on the chain: , and . (by default, change them in Controls). It holds the way you turn it, so you can swing it round to go across a corner.\n" +
                "• New Clean up tab on your phone: it lists the loose blocks (not squared up in a wall, not on the chain, a trailer or a truck), and the block yard will collect them all for half what they cost.\n" +
                "• Buying blocks onto a trailer loads them in neat rows even if you press the button over and over. Before, each lot was dropped on top of the last and they flew everywhere; now each lot goes in the next free spots, stacks no higher than 1.6 m, and stops when the trailer's full by weight.\n" +
                "• The block yard is a drive-through: a lane runs along its south side from the end of West Ave, past the concrete plant and out the far end, so a semi and its lowboy pull straight in, load and drive on out. The stock and the office moved north to make room, and the plant's control house moved back a little off the lane." },
            new Post { date = "Update 41  ·  Nov 21, 2026", title = "Grader running gear like the real thing",
                body =
                "• The motor grader now stands on its wheels the way a real one does: the front axle rocks on a centre pin, and each pair of rear wheels (the tandems) rocks too. It rests on three points, so a bump under one wheel tips that axle or tandem, not the whole machine, and you can see the wheels ride up and down over it.\n" +
                "• Before, it stood on springs spread along the body, and one of them sat out ahead of the front tyres: driving up onto a mound or a bank lifted the front end before the wheels got there, up to a metre in the air, blade and all. In our test over a 60 cm mound the front tyres now stay on the ground and the blade rises less than half as much.\n" +
                "• Multiplayer: the download now includes steam_appid.txt next to the game, which Steam needs to start. Without it a friend's copy said Steam wasn't running even with Steam open." },
            new Post { date = "Update 40  ·  Nov 21, 2026", title = "Autosave, and dirt stays on the bucket lip",
                body =
                "• The game now saves itself every 5 minutes while you play (a small \"Autosaved\" note pops up), and it saves when you close the game or go back to the main menu. It saves into the world you loaded or last saved; a brand new world saves under the name you gave it.\n" +
                "• In a friend's world only the host's game saves, as before.\n" +
                "• Excavator buckets: tipping the bucket towards the dump angle, the dirt that slid out used to drop straight down through the grey lip plate and the teeth. Now it slides out over the lip and the teeth and falls off the end, on every excavator from the 5 t up (the 1.5 t mini's bucket has no lip sticking out)." },
            new Post { date = "Update 39  ·  Nov 21, 2026", title = "Smoother frame rate",
                body =
                "• The game draws about half as many things each frame. The diggable ground used to draw every patch as 11 layers (grass, topsoil, clay, sand, gravel and so on) even where it was all grass; now each patch draws only the kinds of ground it has.\n" +
                "• The town's fixed parts (house walls, roofs, windows, steps, kerbs) are merged into a few big pieces when the game loads, like the trees already were. Fences, sheds and yard trees you can knock over stay as they were.\n" +
                "• Grass far away is thinned out: all of it close up, fewer tufts the further off it is (they're specks at that distance).\n" +
                "• Digging: the dirt clods a bucket or blade cuts are capped at 1,500 in the air at once (2,000 of them took a third of a frame); past that the cut drops straight into the heap like it used to. Redrawing dug ground gets a tighter time budget each frame.\n" +
                "• In our test run, digging went from about 22-29 ms a frame to 16-22 ms on the main thread, and the draw calls from about 9,500-16,000 to 4,700-8,300." },
            new Post { date = "Update 38  ·  Nov 21, 2026", title = "New haul trucks and wheel loaders",
                body =
                "• New models for the haul fleet. The 25 t haul truck is now an articulated hauler: six wheels, all driven, a scow body, and it bends at the hitch to steer, with the front wheels going round with the cab.\n" +
                "• The 60 t mining truck is replaced by the Articulated Haul Truck 50 t: 29.5 m³ rock body, a canopy over the cab, a ladder and handrails. If you owned the old one, your save gives you the new one in its place.\n" +
                "• Two new smaller dump trucks, on the end of the Trucks list: the Dump Truck 5 t (cab-over, 3.6 m³, cheap to run) and the Dump Truck 10 t (6.8 m³). Both have dual rear wheels and a tailgate that swings open as the box tips, and both tow the equipment trailers.\n" +
                "• The compact wheel loader is now the Wheel Loader 6 t, and the 15 t and 30 t loaders are new, on the end of the Dozers & loaders list. All three are articulated: they bend in the middle to steer, and the arms, bucket and front wheels swing with the front frame. The bucket hangs on a Z-bar linkage you can watch work as you tip it.\n" +
                "• The new loaders dig, fill, carry and scrape like the old one; the 15 t fills the 10 t truck in three passes and the 30 t fills the 25 t hauler in three." },
            new Post { date = "Update 37  ·  Nov 21, 2026", title = "The house goes up",
                body =
                "• Build your own houses, part 4: the house. Once the foundation has cured, open the site on your phone (Build tab) and press Have the house built. The crew charges by the size of the house (about $220 a square metre a floor).\n" +
                "• The crew puts it up on your slab while you watch: the walls rise first, then the roof goes on. A one-floor house takes about a minute, two floors a minute and a half. Each plan gets its own colours: siding, trim, a front door with a step and a canopy, windows round every floor, a gable roof over each wing and a chimney.\n" +
                "• When it's built it gets an address on the nearest street and shows on your map. Walk up to it to see whose it is; press E and your phone opens on it.\n" +
                "• Sell it from the phone: it sells for well over what it cost you (the permit, the concrete and the build). A family buys it and moves in; their name's on the house.\n" +
                "• Your houses are saved with the game, built, half built or sold.\n" +
                "• Multiplayer: your friends see your sites and the houses on them, with the concrete as poured and the house as far up as it is. Sites any of you set out appear for everyone, and given-up sites go for everyone." },
            new Post { date = "Update 36  ·  Nov 21, 2026", title = "Pouring the foundation",
                body =
                "• Build your own houses, part 3: pour the foundation. Once your site says ready for concrete, bring a loaded mixer truck, swing the chute over the site and hold E.\n" +
                "• The concrete runs to the lowest spots near where it lands that still need it: the footing trenches fill first, then the slab, levelling off at the top of the footings and the slab. Move the truck round the site to reach it all; anything that lands where the forms are already full runs off onto the ground.\n" +
                "• The blue outline gives way to the concrete as it goes in. The label over the site and the Build tab on your phone show how many m³ are in out of how many it takes (it works it out from how you dug it), and which side still needs filling. A Bungalow takes about 30 m³: four truckloads.\n" +
                "• Concrete in the ground is solid: machines drive on it, and a bucket or a blade stops at it. Dirt dropped on it sits on top.\n" +
                "• Once 97% is in, it cures for 3 minutes (it goes from dark and wet to light grey), and then the site's ready for the house. The house itself comes next update.\n" +
                "• The concrete in your sites is saved with your game. Give up a site and its concrete stays where it is, but you can dig it out again." },
            new Post { date = "Update 35  ·  Nov 20, 2026", title = "The concrete mixer truck and the concrete plant",
                body =
                "• Build your own houses, part 2: the concrete mixer truck and the concrete plant. The truck's on the end of the dealer's Trucks list ($135,000): a tandem-axle ready-mix truck with an 8 m³ drum.\n" +
                "• The concrete plant is east of the block yard, by the landscape supply (on the map). Back the truck in down the lane under the batching tower so the hopper on top at the back is under the loading chute, then press R in the cab (or walk up to the control house) and order 1, 2, 4 or 6 m³, or fill it. It's $145 a m³, paid up front; the drum turns fast while it's charged. Drive off before it's done and loading stops until you back in again.\n" +
                "• On the road the drum keeps turning slowly. Loaded, the truck's about 19 t: it pulls and stops like it.\n" +
                "• To pour: swing the chute with the arrow keys (left / right round the back, up / down to tip it) and hold E. The drum turns the other way and the concrete runs down the chute.\n" +
                "• Concrete stays workable for 20 minutes after it's batched; the cab shows how long is left. Leave it too long and it goes off in the drum: it won't come out and the plant won't top it up. Get out and wash the drum out from the truck's menu.\n" +
                "• For now the concrete lands on the ground, as a puddle that spreads as you pour and goes hard over three minutes. Pouring it into your house site's footings and slab comes in the next update. Puddles aren't saved; the concrete in the drum is." },
            new Post { date = "Update 34  ·  Nov 20, 2026", title = "Build your own houses: plans, setting out, levelling the pad and digging the footings",
                body =
                "• Build your own houses, part 1: your phone has a new Build a house tab with ten house plans, from a 5 x 10 m tiny home to a U-shaped ranch and a two-storey duplex. Each has its own footprint, its own footings and how deep they go.\n" +
                "• Pick a plan and set it out on open ground on the town's or the claim's dig field: it follows where you look. Q / E or the mouse wheel turns it, Page Up / Page Down raises or lowers the pad 10 cm at a time, Enter or a click sets it down (the plans and permit cost $450 to $2,800), Backspace or a right click puts the plans away. It goes red, with the reason, where it can't go: off the dig ground, over a street or a house, on top of another of your sites, on ground that drops more than 2 m across it, or with something in the way.\n" +
                "• Set down, a blue outline shows the work: the pad, levelled to one height, and the footing trenches round the outside and under the load-bearing inside walls, dug to a depth below the pad.\n" +
                "• As you work, each metre of pad turns green once it's level (to within 7.5 cm), and patches still standing too high show orange on top of the dirt. Each stretch of footing turns green once it's dug down to depth (to within 8 cm, deeper is fine). You don't have to get every last spot: 92% of the pad and 90% of the footings will do.\n" +
                "• Over the site you see how far along it is, and up close where the pad still needs work. The Build tab shows the same with progress bars. Once the pad and the footings pass, the site is ready for concrete. The concrete truck, the concrete plant, pouring and the house itself come in the next updates.\n" +
                "• Your construction sites are saved with your game. In multiplayer they're only on the game that set them out, for now." },
            new Post { date = "Update 33  ·  Nov 20, 2026", title = "Chain crash fixed, and set-down blocks stay put",
                body =
                "• The game no longer crashes when you let the excavator's chain down (H). Just let down, the chain is a few millimetres long with no link to draw yet, and asking the graphics card to draw no links at all crashed the game.\n" +
                "• A concrete block set down on the ground stays where you put it. Clods landing on it or rolling against it, dirt heaped up round it and the ground rising beside it no longer shove it about.\n" +
                "• Only equipment moves a set-down block: drive a machine into it and it pushes, swing a block on the chain into it, or hook it and lift it. Dig the ground out from under it and it drops.\n" +
                "• A block knocked over onto its side still holds back the dirt round it." },
            new Post { date = "Update 32  ·  Nov 20, 2026", title = "Loader wheels and bucket, trailer grip and sway, blocks, the lifting chain, and smooth layers in cut walls",
                body =
                "• The wheel loader has its front wheels back. Both left wheels were saved under one name, so the rear one took the front one's tyre away.\n" +
                "• The wheel loader's bucket really digs now. It used to take dirt from a small circle in the middle of its edge while the rest of the bucket slid through the heap. Now its whole width cuts: drive it flat into a heap and it fills, curl it back to top it up, and on flat ground with the arms right down it scrapes up a load. A full bucket pushes the rest ahead of it. The skid steers dig the same way.\n" +
                "• Concrete blocks set down on a trailer deck are chained down by themselves once they stop moving, like parked machines. Undo the chains by hand and they stay loose until they're lifted off.\n" +
                "• Chained blocks now count toward the trailer's weight, so a loaded trailer grips like a loaded one. The springs soften to what it's carrying, so an empty trailer no longer skips over bumps and slides in corners.\n" +
                "• The hitch damps the trailer swinging, so after a sharp turn it settles straight behind the truck instead of wagging side to side.\n" +
                "• Dirt dropped on a concrete block slides off beside it, instead of ending up in the ground under the block.\n" +
                "• A block set down on loose dirt presses in by its weight: the dirt under it packs, some squeezes out round its edges, and the block sits down in it. A 3.65 t barrier block sinks in much further than a half block.\n" +
                "• The excavator's lifting chain has a big yellow hook you can see from the cab.\n" +
                "• Let down, the chain runs out a link at a time instead of appearing. Hanging free, it swings with the arm and lies on the ground when it reaches it. Stowed, it reels back up.\n" +
                "• With the chain down, the dump marker becomes a small ring around the hook that shows how close a block's loop has to be. It turns green when a loop is in reach.\n" +
                "• A block on the chain bangs into the bucket, the arm and everything else instead of passing through them.\n" +
                "• The chain's length can be changed: Y lets it out and U takes it in (both can be rebound in Controls). It never gets shorter than it takes for a block to hang clear below the bucket.\n" +
                "• Cut walls show their layers (topsoil, clay, sand, gravel) in level bands that run along the wall, instead of jagged teeth of one layer stabbing down into the next.\n" +
                "• The wheel loader's bucket knows which way it opens, so a curled and raised bucket keeps its load instead of tipping it out.\n" +
                "• The mouse stays inside the game window on the menus too, and the lock is set again whenever the game comes back into focus, so the cursor no longer wanders onto your other monitor." },
            new Post { date = "Update 31  ·  Nov 20, 2026", title = "No more dirt mound in front of the bucket",
                body =
                "• Digging with an excavator no longer builds a pointed mound of dirt in front of the bucket. A bucket dragged through the dirt now fills to three quarters even before you curl it, so far less dirt spills out of it while you dig.\n" +
                "• Dirt a full bucket can't hold spills off the back onto the floor of the trench, spread across the bucket's width, instead of piling up in front of the mouth where the bucket kept cutting it again and again.\n" +
                "• Dirt shoved by the back and sides of the bucket is spread out too, not dropped in one spot.\n" +
                "• The machines behind the main menu dig the same way." },
            new Post { date = "Update 30  ·  Nov 20, 2026", title = "Smoother dozer pushing",
                body =
                "• Pushing dirt with a dozer runs a lot smoother. The clods in front of the blade work out what they bump into about twice as fast, so all three dozers hold a higher frame rate while the heap grows.\n" +
                "• The big mining dozer no longer freezes the game for half a second at a time once its heap gets huge. Dirt it can't turn into clods is spread out instead of stacked into one tall spike, and the heap settling is kept to a few milliseconds a frame.\n" +
                "• The dirt looks and behaves the same as before: same clods, same heaps, same slopes." },
            new Post { date = "Update 29  ·  Nov 20, 2026", title = "A real dig site behind the main menu",
                body =
                "• The main menu now shows the real game: a 20 t excavator digging a trench and loading a haul truck, the truck tipping its load, and a dozer pushing a berm, all with the same dirt as when you play (the bucket cuts and scoops, clods fall and roll, piles slump).\n" +
                "• When you start or load a game, the machines pack up and every bit of ground they touched goes back as it was. Nothing they dig carries into your world, and no gold or rocks get uncovered." },
            new Post { date = "Update 28  ·  Nov 20, 2026", title = "Pressing down, no spikes, wide pours, quick invites",
                body =
                "• Pressing the bucket down flat (to take the weight off the tracks and turn) no longer shoves the dirt round and round under it, which lagged the game. It packs the dirt and lifts the machine.\n" +
                "• No more spikes of dirt in front of the bucket: clods that come to rest spread over their own size instead of standing up in one 12.5 cm square, the big buckets leave no uncut columns, and dirt that won't fit spreads across the mouth.\n" +
                "• Skid steers, loaders and excavators pour out along the whole edge of the bucket, not just from the middle.\n" +
                "• Multiplayer: once your hosted game has loaded it asks who you want to invite, and friends with the game open are at the top of the list." },
            new Post { date = "Update 27  ·  Nov 20, 2026", title = "A full bucket keeps pulling",
                body =
                "• A full excavator bucket no longer stops dead in the dirt like it hit concrete. Drag it in with the stick or curl and it keeps cutting: what it slices off heaps up in front of the mouth and gets pulled (or pushed) along with the bucket, so you can still drag dirt towards you to clean up or back-fill." },
            new Post { date = "Update 26  ·  Nov 20, 2026", title = "Concrete blocks, a bucket chain and two giant machines",
                body =
                "• Concrete wall blocks: the landscape supply now has a block yard next door selling precast blocks in six sizes (half 2×2×2 ft, the 2×2×4 ft lock block, long 2×2×6 ft, big 2.5×2.5×5 ft, cap 1×2×4 ft and the 3×3×6 ft barrier). Back a trailer or a dump truck into the painted bay, buy at the office, and they load them on for you.\n" +
                "• Chain them down (look at a block, F: one block or the whole load) before you drive off. Loose, they slide about.\n" +
                "• Every excavator has a lifting chain on the bucket linkage: H lets it down, put the hook by a block's loop and press H again to hook it, lift and swing it over, set it down and H lets it go. Unload them one at a time and stack them.\n" +
                "• Blocks hold back dirt: stand a row on the ground and pile dirt behind it and it stays behind the wall instead of slumping through. Build retaining walls on a hillside.\n" +
                "• New: the Mining Shovel 150 t, a massive excavator with a 12.5 m³ bucket, and the Mining Haul Truck 60 t. Both at the dealer.\n" +
                "• The wheel loader and the dump trucks are rebuilt with the same detailed look as the rest of the fleet.\n" +
                "• Dozers don't bounce: cutting with the blade down, the ground's push on the blade was jumping about from moment to moment and the machine porpoised along its cut, worst on the mining dozer. It's smooth now.\n" +
                "• A bit lighter to run: the trees, bushes and rocks round the map were drawn one by one (a third of everything drawn). Now they're drawn in big batches, 40% fewer things to draw. Redrawing the dug ground takes less of each frame while a friend is pushing dirt. (Two-player dozing and digging is still heavy: more to come.)\n" +
                "• Blocks are saved with your world (chained ones stay chained) and show up for your friends in multiplayer.",
            },
            new Post { date = "Update 25  ·  Nov 20, 2026", title = "Smooth graded roads and clean cut walls",
                body =
                "• The grader cuts real roads: the moldboard spreads the dirt it carries into the low spots behind it and cuts to the machine's height averaged over the last few metres (it hangs between the front wheels and the tandems), so one pass over lumps and holes leaves an even road with a windrow at the side. A shallow skim shows as dirt, not grass, and the fill is packed so your tyres don't rut it.\n" +
                "• Smooth ground is drawn smooth: a graded road or a trimmed floor no longer gets the lumpy look of freshly dug dirt.\n" +
                "• Cut walls look right: the walls of ditches, pits and dozer cuts are drawn as clean faces instead of saw teeth and long stretched streaks, and a deep pit wall shows its layers (topsoil, clay, sand) in bands. No more grass showing through at the corners.\n" +
                "• Sitting in a machine on a slope, you lean with it instead of staying bolt upright (your friends too).\n" +
                "• Fixed: bits of dirt shooting straight up out of the ground around a digging excavator (they were starting out under the dirt and popping up to the top).",
            },
            new Post { date = "Update 24  ·  Nov 20, 2026", title = "Dozers bite in, and a friend's pushing doesn't lag you",
                body =
                "• Dozers cut properly: lower the blade and drive in and it takes the topsoil as deep as the blade is set, all the way along. Before, the heap building up in front of the blade held the cut up and the ground lifted the machine instead.\n" +
                "• Skid steers: tip the bucket down and drive into the dirt and the edge cuts in, keeping the dirt while it's cutting. Lift it out still tipped down and it pours.\n" +
                "• Fixed: watching a friend push dirt lagged badly. Your game made 16 times as many clods for their blade as for your own (one for every small square of the finer ground); now it's the same as yours.",
            },
            new Post { date = "Update 23  ·  Nov 19, 2026", title = "You have to scoop: and the ground is twice as fine",
                body =
                "• Shoving the bucket straight down as hard as it goes no longer digs a hole or fills it, and no dirt sprays everywhere. The teeth only creep in a little and the ground pushes the machine up.\n" +
                "• To fill the bucket you have to drag it through the dirt with the stick or the curl, cutting edge first. The dirt comes in at the mouth where it's cut, not popping up inside.\n" +
                "• An opened-out bucket only holds a little (under half): curl it in to fill it. Dirt stays packed in while you're cutting and while the bucket's still down in its hole, and pours out when you lift it out opened.\n" +
                "• The ground is now in 12.5 cm squares (was 25 cm): ditches, holes and heaps show far more detail.\n" +
                "• And it's faster than before: the ground near you redraws in quarters so digging only redraws the bit you're in, and a slow step in updating the ground you drive on (about 12 ms every time you dug) is gone. Pushing dirt with a dozer runs about as fast as before on the twice-as-fine ground, standing by is faster.\n" +
                "• Fixed: dirt the bucket heaped over, or shoved while opened out, was dropped right on top of the bucket.",
            },
            new Post { date = "Update 22  ·  Nov 19, 2026", title = "The bucket digs exactly where it goes",
                body =
                "• The excavator bucket now cuts the ground in its own shape: every part of the bucket, the teeth, the floor, the back and the sides, takes out the dirt it moves through. No more bucket sinking into dirt that's still drawn, and the hole it leaves is the shape of the bucket.\n" +
                "• It really scoops: dirt only goes into the bucket when the cutting edge leads (curling, crowding, dragging in), and the clumps come in at the mouth where it was cut, instead of appearing at the back.\n" +
                "• Curl out into a pile, swing sideways or push with the back of the bucket and it shoves the dirt along like a small blade. Nothing jumps into the bucket.\n" +
                "• The teeth bite into hard ground the way they point, and they have their own hitbox now, so they don't poke through things.\n" +
                "• The ground pushes back: force the bucket, the stick or the boom into hard ground faster than it can cut and the arm stalls and the machine lifts up on it, like a real one. Lower a dozer or 5 t blade into the dirt and it lifts the front, the same as on pavement.\n" +
                "• Fewer clumps: far fewer clods drawn on loose dirt, no clods flicked up by the teeth, fewer off a dozer's heap.\n" +
                "• Clods keep their size: what falls out of a bucket, a loader or a truck bed lands as big as it was inside, instead of turning into little ones.",
            },
            new Post { date = "Update 21  ·  Nov 19, 2026", title = "Dug dirt you can see the detail in",
                body =
                "• Loose dirt now slides off in every direction, diagonals too, so heaps and the sides of holes come out rounded and natural instead of square pyramids with big flat faces.\n" +
                "• Dug and dumped dirt is drawn lumpy, a few centimetres up and down at each point, so the small 25 cm facets show instead of looking like one smooth plane. (Only the look: what you dig and drive on is the same.)\n" +
                "• Fixed: digging from inside a machine redrew the ground you dug in big 1 m triangles until you got out (it went by the wrong camera). It stays fine and detailed while you dig now.\n" },
            new Post { date = "Update 20  ·  Nov 19, 2026", title = "Finer ground: straight ditches and holes",
                body =
                "• The dirt is now in 25 cm squares instead of 50 cm, so a bucket digs ditches and holes with walls that go straight down (1 m deep right next to untouched ground).\n" +
                "• Firm ground holds a straight wall: topsoil up to about 1.5 m, clay higher. Sand and gravel still cave in, and firm ground over a sand seam falls in when the sand runs out from under it.\n" +
                "• Faster: far-off ground is drawn with fewer facets (and fills in as you get close), the ground near a working blade redraws quicker, and the clods bump into each other far more cheaply. Frame rate is up and the worst hitches are about half as long.\n" +
                "• Your saved worlds load onto the finer ground with everything you dug kept as deep as it was.\n" },
            new Post { date = "Update 19  ·  Nov 19, 2026", title = "Dirt rolls in clods in front of the blade",
                body =
                "• Pushing dirt with a dozer or grader now cuts the ground into small clods that roll and tumble in front of the blade, pile up against each other and spill off the ends, then settle back into the ground where they stop. No more dirt jumping from one square to the next.\n" +
                "• The ground redraws near you first and in small pieces each frame, so the cut follows the blade smoothly.\n" +
                "• The blade no longer digs itself in: when the nose dips into the cut it keeps cutting at the depth you set, instead of diving deeper and deeper.\n" +
                "• Multiplayer: when your friend pushes dirt you see their clods rolling in front of their blade, and the ground you both end up with is the same. Small dirt piles show up for everyone too.\n" },
            new Post { date = "Update 18  ·  Nov 19, 2026", title = "Town ground fixed, trench markers follow the ground",
                body =
                "• The town's ground was built wrong: the hills from the edge of town were squeezed in toward the yards (so some lots sloped), and a strip along East Ave and the north edge sat 8 m down. It now lies flat in town and meets the hills properly. Your saved worlds are moved onto the fixed ground when you load them, with everything you dug kept as deep as it was.\n" +
                "• The blue trench marker follows the ground along its length (on a slope it used to float level over the low end), and the job is measured the same way: dig that deep below the ground at each point.\n" },
            new Post { date = "Update 17  ·  Nov 19, 2026", title = "Trailer decks move right away for everyone",
                body =
                "• When a friend tilts a trailer's deck or works its ramps, it starts moving on your screen straight away (it used to wait for the trailer's next update, up to half a second plus the lag).\n" +
                "• Tilting or levelling the deck of a trailer hitched to a friend's truck now works: before, their game put it straight back.\n" },
            new Post { date = "Update 16  ·  Nov 19, 2026", title = "Options on the main menu",
                body =
                "• The main menu has an Options button: set the sound and music volumes, graphics, the camera and mouse, the excavator controls and every key binding before you load into a world. It's the same settings as the pause menu, and they're saved for next time.\n" },
            new Post { date = "Update 15  ·  Nov 19, 2026", title = "Down and Dirty, and every excavator function at once",
                body =
                "<b>New</b>\n" +
                "• The game is called Down and Dirty everywhere now: the window, the exe (Down and Dirty.exe) and the download. Your saved worlds come over from the old name by themselves the first time it starts.\n" +
                "• Excavator: the machine panel shows what's moving right now (\"stick in + curl + swing left\"). Stick, swing, boom and bucket have always worked all at once in the game; if a combination doesn't take, it's the keyboard: many can't register some three- or four-key combinations, especially I/J/K/L held with W/A/S/D. The number pad works the right hand too (8/5 boom down/up, 4/6 curl/open), and is usually wired apart, so all four go together. A controller does all four at once as well.\n" },
            new Post { date = "Update 14  ·  Nov 19, 2026", title = "Solid multiplayer, a working main menu, lofi beats and real machine sounds",
                body =
                "<b>Multiplayer</b>\n" +
                "• Tested for hours with scripted players in 2 and 3 player games, on a perfect connection and on a bad one (up to a quarter of a second of lag with 15% of the updates lost): walking, driving, digging the mine and the town, buying machines, loading and dumping trucks, the wash plant and the gold, crew jobs and their pay, towing, two people grabbing the same seat, leaving and rejoining, and saving, loading and hosting again. Everyone's world matched every time.\n" +
                "• Friends' machines move smoothly even on a laggy connection: they're drawn a moment behind, between the updates they send, so a late or lost update no longer makes them stop and start.\n" +
                "• Dirt piles are shared: piles a friend dumps (and digs away) are the same in your game, and a friend joining gets the piles already there.\n" +
                "• When the host closes the game, friends go back to the main menu with a message (before, they were left in a frozen copy of the world). With three of you, the game ends for both friends, rather than one of them quietly taking over a copy.\n" +
                "• Joining a friend while you're in your own world loads their world fresh, and leaving their game takes you back to the main menu, so you never carry a stale copy into the next game.\n" +
                "• When a friend leaves, their machines stay where they parked them, run by the host (before, every player tried to take them over).\n" +
                "<b>Main menu</b>\n" +
                "• Behind the menu, a crew at work: an excavator digs a pile and loads dump trucks that take turns, while a dozer keeps pushing dirt up to it.\n" +
                "• Every menu now has the same look as the equipment dealer: the main menu, the pause menu and its settings, the key bindings, the machine panels, the messages and the what-to-test list.\n" +
                "<b>Music</b>\n" +
                "• Five chill lofi tracks, made for the game (so they're free to stream and share), shuffled with a crossfade. They play in the menus and while you play, a little quieter when you're in a machine. Esc > Audio: music volume, music while playing on or off, and Next song.\n" +
                "<b>Sound</b>\n" +
                "• New machine sounds: the diesel has an idle and a working sound and revs between them; the hydraulic pump whines while the arm, blade or bed moves; it groans when the bucket digs hard or a ram is held at the end of its travel; the blade scrapes as a dozer or grader cuts; tracks clank as they roll; the bucket's teeth scrape through the dirt; and dirt and gravel rattle as they pour out of a bucket or a truck bed. Friends' machines are heard too.\n" +
                "• Pausing a single-player game stops the world's sounds (the music carries on).\n" },
            new Post { date = "Update 13  ·  Nov 19, 2026", title = "Trenches of every kind, careful digging, a town that isn't copy-paste",
                body =
                "<b>New</b>\n" +
                "• Trench jobs vary: a drainage ditch down the side of the lot, a ditch along the front yard, a trench across the back yard, a drain pipe trench from the downspout, or a trench along the side of the house. Each one has its own length (about 5 to 18 m), depth (40 cm to 1.2 m) and width (40 cm to 1 m), and the pay follows the size. Driveways ask for different gravel thicknesses too (5 to 12 cm).\n" +
                "• Be careful on their lot. Hit the house, the mailbox, a fence, the hedge, the shed, a tree or the porch with a machine (or a trailer) and the customer takes a share off the bill to fix it (10% for a mailbox, 20% for the house...). Digging right up against the foundation, under the mailbox post or into a tree's roots counts too. The customer's text warns you what's close to the work. Mailboxes and fence sections get knocked over, and it's saved and shows for your friends. Wreck something where you don't have a job and they send you the bill.\n" +
                "• The trench is marked with a see-through light blue box exactly as wide and as deep as it has to be dug, with an orange outline on the ground. A driveway shows a blue slab as thick as the gravel has to be.\n" +
                "• Finding the house: an orange beacon stands over every job's house, the job's text tells you which way to turn coming into town and which house it is (\"turn right on West Ave, then left onto Birch Ln. Number 111 is the sixth house on your left\"), there are street signs at every corner, and a welcome board where the road comes in lists your jobs and the turn for each.\n" +
                "• The town is all different now: houses of different sizes and depths, one or two storeys, gable, hip or flat roofs, single or double garages, 12 wall colours and 6 roof colours, porches, shutters, flower beds, chimneys, picket or wood fences, hedges, garden sheds and different trees.\n" +
                "<b>Fixed</b>\n" +
                "• A driveway passes when the gravel is laid to its thickness, give or take a centimetre and a half.\n" },
            new Post { date = "Update 12  ·  Nov 19, 2026", title = "Dump truck hitches, readable prompts",
                body =
                "<b>New</b>\n" +
                "• Both dump trucks (the single-axle and the 25 t haul truck) have a pintle hook under the back bumper. Tow the tilt-deck or gooseneck trailer with a skid steer on it behind a load of gravel, unhitch at the customer's, dump the gravel on the drive and spread it.\n" +
                "<b>Fixed</b>\n" +
                "• The text you get when you look at something (like the landscape supply bin) no longer spills out of its box: it sits on a dark backing and wraps neatly when it's long.\n" +
                "• The bucket / dump box bar at the bottom grows to fit its message, so BUCKET FULL and its tips aren't cut off.\n" +
                "• The mouse stays inside the game window while a menu, the map or the phone is open, so it can't wander onto another monitor.\n" },
            new Post { date = "Update 11  ·  Nov 19, 2026", title = "Crew jobs, a real map and a minimap",
                body =
                "<b>New</b>\n" +
                "• Jobs in multiplayer: everyone sees the same customers and texts. When you accept a job you pick <b>Just me</b> (it's yours and you get all the pay) or <b>Share with crew</b> (anyone can work it and finish it, and the pay is split evenly between everyone in the game). Your friends' answers show in the conversation with their names, and a friend's own job shows who took it.\n" +
                "• A much more detailed map (M): the real ground seen from above, shaded hills with contour lines, the roads, the buildings, the trees, the houses in town with their numbers and the street names, and the dig grounds coloured by how deep they're dug (piles show lighter). Scroll to zoom, drag to move it, or use the buttons to zoom, centre on you or see the whole map.\n" +
                "• Every machine has a little top-down icon on the map that looks like it (excavators, dump trucks, pickups, loaders, skid steers, dozers, graders, semis, trailers) and turns the way it's facing. Players are arrows pointing where they're looking: you in red, friends in blue with their names.\n" +
                "• A minimap in the bottom right that follows you, with the phone's new-message notice just above it.\n" +
                "<b>Changed</b>\n" +
                "• The compass at the top is tidied up: N, E, S, W and the in-betweens, a small pin for each place, and the names and distances underneath in two neat rows. The places closest to where you're looking get their names first, and names never pile on top of each other.\n" +
                "• The movement hints in the top left no longer print over the map / help line.\n" +
                "<b>Fixed</b>\n" +
                "• Multiplayer: a machine chained on a friend's trailer no longer spins its tracks or wheels on your screen.\n" +
                "• Multiplayer: a friend's trucks, trailers and the machines on them no longer go, stop dead and speed up again. They keep moving smoothly between updates.\n" },
            new Post { date = "Update 10  ·  Nov 19, 2026", title = "The town: customers, your phone, gravel jobs",
                body =
                "<b>New</b>\n" +
                "• A town over the hill east of the mine: follow the new road from the heavy-equipment yard through the pass. Three streets (Birch Ln, Maple St, Cedar Ave) with 48 houses, each with a driveway, a yard and a mailbox.\n" +
                "• Your phone (P, or D-pad left on a controller). People in town text you when they need work done: a gravel driveway or a drainage ditch down the side of their lot, and what they'll pay. Accept or decline right in the conversation.\n" +
                "• Accepted jobs are staked out with orange flags and pinned on the map (M). The phone shows how far along each job is, and once it passes you tap Finish & get paid. Neat work gets a tip.\n" +
                "• Gravel driveway: dump gravel on the drive and spread it out with a skid steer or loader, at least 6 cm over 90% of it, with no pile over 30 cm left. Drainage ditch: dig it 0.6 m deep along the stakes.\n" +
                "• Landscape supply on the south side of town: back a truck under the bin and buy gravel, sand or topsoil by the cubic metre. It pours into the bed.\n" +
                "• The yards in town are diggable ground like the mine (you can't dig under the houses or the streets). Machines, dumping, the metal detector and multiplayer all work there, and the town is saved with your game.\n" },
            new Post { date = "Update 9  ·  Nov 19, 2026", title = "New shop, deep digging, fast dumps",
                body =
                "<b>New</b>\n" +
                "• The equipment dealer is redone: categories down the side, a picture of every machine, and hover over one for what it is, its price and its full spec sheet (weight, size, bucket or box, speed, fuel, hitches).\n" +
                "• A dragged bucket reshapes undug ground: open the bucket and pull it across the grass and it shaves the high spots and pushes the dirt along, like grading with a real excavator.\n" +
                "<b>Changed / fixed</b>\n" +
                "• Wash plant upgrades are saved with the game.\n" +
                "• Dig much deeper: bedrock on the claim is now 12 m down (was 4.5 m), and off the claim you can go 6 m. The 90 t reaches about 7 m below its tracks, all of it diggable. The gravel keeps getting a little richer down toward bedrock.\n" +
                "• Dump trucks: a fully open tailgate lets the load rush out in about 4-5 seconds, whatever the size of the truck (the big ones took half a minute).\n" +
                "• Controller: with a menu or shop open the sticks only move the pointer, your character stays put.\n" +
                "• Controller, excavators: hold RT or LT to drive the tracks and steer them with the left stick. The D-pad still spins on the spot.\n" },
            new Post { date = "Update 8  ·  Nov 19, 2026", title = "Controller support, wide lowboys, dump marker",
                body =
                "<b>New</b>\n" +
                "• Controller support (Xbox / PlayStation pads). Triggers for gas and brake, sticks for steering and the machine controls, with proportional control. On menus and in shops the left stick moves the pointer and A clicks. The whole layout is under Help (F1).\n" +
                "<b>Changed / fixed</b>\n" +
                "• RGN lowboys are wider (25 t: 3.4 m, 55 t: 4.3 m, 95 t: 5.2 m), so the 50 t, 70 t and 90 t excavators' tracks sit on the deck instead of slipping off the edge.\n" +
                "• Excavator dump marker: the green ring now shows where the load lands once the bucket opens, not under the teeth (they were up to 1.7 m off with the bucket curled).\n" +
                "• Multiplayer: you see the dirt falling out of a friend's dump truck, bucket or loader when they dump.\n" +
                "• Multiplayer: a machine gets chained on a trailer even while your friend sits in the truck.\n" +
                "• Haul Truck 25t (and the single-axle truck): low gears pull hard at a crawl, and the tandem's diffs come locked. Loaded, it climbs an 18° hill forwards or backing up (it used to stall halfway).\n" },
            new Post { date = "Update 7  ·  Nov 19, 2026", title = "Multiplayer: trailers, wheels, wash plant",
                body =
                "<b>Multiplayer fixes</b>\n" +
                "• Trailers stay in sync: whoever drives the truck runs its trailer, and everyone else sees it follow on the hitch, wheels rolling, deck tilting, ramps and gooseneck moving.\n" +
                "• A parked trailer belongs to whoever used it last; hitch it or use its menu and it's yours.\n" +
                "• Trailers bought on their own (bowser, tilt deck, gooseneck) now show up for everyone, and after loading a save.\n" +
                "• Friends' pickups and dump trucks roll their wheels on your screen.\n" +
                "• The wash plant is shared: the host's plant does the washing, and everyone sees what's in the hopper and the sluice. Dump into it on any game and it goes in. Cleaning up the sluice pays whoever cleans it.\n" +
                "• A friend's gooseneck ball shows in their pickup's bed.\n" +
                "<b>Also fixed</b>\n" +
                "• Haul Truck 25t: the back axle was stuck under the truck and didn't drive. Both rear axles show and pull now.\n" +
                "• Fuel bowser (and every trailer): \"Set it back upright\" shows whenever it's leaning over, hitched or not. Hitched, it stands back up with its ring on the hook.\n" +
                "• Repositioning or towing a truck that's rolled on its side keeps the way it was pointing, and its trailer comes back upright behind it.\n" },
            new Post { date = "Update 6  ·  Nov 19, 2026", title = "Trailer fixes, $75 gold, camera zoom",
                body =
                "<b>Changed / fixed</b>\n" +
                "• Tilt-deck trailer: you can tilt the deck with a machine chained on; it tilts with the deck.\n" +
                "• Gooseneck trailer: both ramps are there now (the second one was missing).\n" +
                "• Dump box tailgates swing out the back as the box tips, instead of into the box.\n" +
                "• Pickup: letting off the gas coasts instead of braking hard; fixed the wheels locking up around 18 km/h with a heavy trailer on.\n" +
                "• Trailer brakes only come on when you brake (or stop): no more dragging over bumps and round corners.\n" +
                "• A chained machine's wheels no longer drag the trailer along.\n" +
                "• The pickup pulls the 5 t excavator on the tilt trailer in 2WD on flat ground (about 30 km/h in 8 s).\n" +
                "• A tipped trailer stays put instead of gliding along on its side, and its menu can set it back upright.\n" +
                "• Repositioning or towing a truck brings its trailer back upright, straight behind it.\n" +
                "• Gold sells for $7,500 a gram ($75 per 0.01 g).\n" +
                "• Pickup cab: your feet, the pedals and the seat no longer stick out under the truck.\n" +
                "• Driving: switching to first person (V) looks straight ahead; the scroll wheel zooms the third-person camera.\n" +
                "• Tracked machines no longer creep sideways down slopes and heap flanks, parked or driving.\n" +
                "• An angled blade carries more of its load, so less rolls off the side.\n" +
                "• Loader buckets fill at any angle short of dumping (the HUD's \"flat\"), and fill when you shove into a pile even if it stops you.\n" },
            new Post { date = "Update 5  ·  Nov 18, 2026", title = "Equipment trailers, heavy dirt and proper towing",
                body =
                "<b>New</b>\n" +
                "• 7 t tilt-deck equipment trailer (bumper-pull, $9,500 at the dealer). Hitch it to the pickup's hook, tilt the deck down from its menu, drive a skid steer on over the back, then level the deck and the machine is chained down.\n" +
                "• 10 t gooseneck equipment trailer ($14,500) with folding ramps at the back: lower them from its menu, drive on, park, fold them up.\n" +
                "• Gooseneck ball for the GMT400: fit it from the pickup's menu (dump box empty and down). It locks the dump box while it's in. Back the truck in under the gooseneck's coupler to hitch.\n" +
                "• Both trailers are built for the three skid steers and the 5 t compact excavator. Anything else isn't chained down.\n\n" +
                "<b>Changed / fixed</b>\n" +
                "• Dirt in buckets and truck beds feels heavy now: it sits still over bumps and gentle starts, shifts with a thud on a hard jolt, and doesn't bounce about like packing peanuts.\n" +
                "• Skid steers keep their load: a full bucket carried low and curled back loses only a few percent through a hard reverse.\n" +
                "• A tipped bucket still pours freely.\n" +
                "• Trailers have their own brakes: the truck's brake controller brakes the trailer to match, so a full fuel bowser no longer shoves the pickup into a spin or a jackknife when you slow down. Stopped, they hold it; pull away and they let go.\n" +
                "• Pickup anti-lock brakes: the wheels don't lock and slide out under hard braking.\n" +
                "• Hitched trailers collide with the truck again (only the tongue at the hitch passes through), so you can't drive into your own trailer.\n" +
                "• The bowser's tandem axles have softer, longer-travel springs and the hitch pitches further, so the rig flexes over humps." },
            new Post { date = "Update 4  ·  Nov 18, 2026", title = "Blade tilt, blade angle, new skid steers",
                body =
                "<b>New</b>\n" +
                "• Dozer blade tilt: R drops the left end, T drops the right end. Good for cutting a ditch or crowning a road.\n" +
                "• Dozer blade angle (swivel): G swings it left, H swings it right. An angled blade rolls the dirt off its trailing end into a windrow beside you.\n" +
                "• All three dozers have it (the mining dozer swivels a bit less).\n" +
                "• GMT400 pickup: X switches 2WD / 4-HIGH / 4-LOW, Z locks the rear diff. 4-low pulls a full fuel bowser up a steep hill.\n" +
                "• Heavy machines pack loose dirt down under their tracks: cross a berm with the 66 t dozer and its ruts sink in. Light machines hardly pack it.\n\n" +
                "<b>Changed</b>\n" +
                "• Skid steers rebuilt: the stand-on, the wheeled skid steer and the compact track loader all have new bodies, cabs, lift towers, longer two-piece arms and a deeper low-back bucket.\n" +
                "• Track loaders get proper undercarriages: drive sprocket with teeth, idlers and bottom rollers.\n" +
                "• Machines no longer creep down hills when parked or with you in the seat (tracks grip up to about 42°).\n" +
                "• Heavy machines ride smoother and heavier over rough cuts; the 1 t loader and mini excavator stay twitchy and tippy.\n" +
                "• The pickup has a bit more power and its tyres keep their grip when they spin; W while rolling back drives instead of braking.\n" +
                "• Fixed: after unhitching the fuel bowser, the truck could drive straight through it.\n" +
                "• The bowser now collides with everything again once you pull away." },
            new Post { date = "Update 3  ·  Nov 18, 2026", title = "Saved worlds, a main menu, and heavy haul",
                body =
                "<b>New</b>\n" +
                "• A main menu: Single Player (start a new world, or load / delete a saved one) and Multiplayer (host a new or saved world over Steam, or join a friend).\n" +
                "• Save your world from the pause menu (Esc). Single player saves and multiplayer saves (made by the host) are kept apart. A save keeps the dug ground, every machine and trailer (where they are, fuel, the pickup's tidy tank and dirt in the box, a lowboy's gooseneck on or off, a bowser's fuel and what it's hitched to), dirt piles, your money and gold, and where you stand.\n" +
                "• Main Menu button in the pause menu (it asks first: unsaved progress is lost).\n" +
                "• Semi trucks: 25 t, 55 t and 95 t, each with a removable-gooseneck (RGN) lowboy. Detach the neck, the deck drops, drive a machine on, park it and it's chained down; hook the neck back on and haul it.\n" +
                "• The starter truck is now a GMT400 3/4-ton 4x4 pickup with a removable 420 L tidy tank in the box.\n" +
                "• A 3,500 L field fuel bowser trailer: hitch it to the pickup, unhitch it on site, refill it at the pump from the scroll menu.\n" +
                "• This dev blog, and a test checklist on the left of the screen.\n\n" +
                "<b>Changed / fixed</b>\n" +
                "• The scroll menu on machines: the selected option is readable now (same size, bold) and the box fits long options.\n" +
                "• Machines chained on a trailer no longer spin their tyres or roll their tracks as the trailer moves.\n" +
                "• Removed the \"scroll to choose\" hint under the machine menu." },
            new Post { date = "Update 2", title = "In the cab",
                body =
                "<b>New</b>\n" +
                "• First-person cab view shows your own arms and legs working the joysticks, levers and pedals." },
            new Post { date = "Update 1", title = "Machine menu, towing and fuel",
                body =
                "<b>New</b>\n" +
                "• Look at a machine and scroll for its menu: refuel from a tidy tank, reposition it, or pay for a tow anywhere on the map.\n\n" +
                "<b>Fixed</b>\n" +
                "• Dealer deliveries land on clear ground.\n" +
                "• Dozer berms build up properly in front of the blade." },
        };

        public const string TestListVersion = "2026-11-22e";

        /// <summary>What's new in this build to try out.</summary>
        public static readonly string[] TestList =
        {
            "Doze and dig on your big save: the frame rate is higher than in Update 128",
            "Doze dirt over a river bank or cliff edge with the 66.5 t: no tall poles of dirt with clods riding up them",
            "Get in an excavator with a controller: LT and RT drive the left and right tracks forward, LB and RB drive them back",
            "In the excavator with a controller, the D-pad's left and right work the thumb",
            "Dig into a creek's bank with the excavator: the ground further back from the bucket stays as it was",
            "Climb a steep pile with a dozer until it stalls: it holds, it doesn't roll back. Let go of the lever on the slope: it stays",
            "Park a dozer, push dirt up against its tracks with another machine, get in and drive out",
            "Drive the jetboat flat out and turn hard: it swings round quickly and stays upright",
            "Buy sticky charges at the equipment dealer, throw one on a grey stone face (Y, then hold R) and stand back: it blasts out loose rocks you can push or grab",
            "Get in the passenger seat of a pickup or dump truck from the look-at menu; with a friend driving, they see you sitting there",
            "Park several dozers and excavators and check the frame rate is better than before",
            "Doze dirt back and forth with the 66.5 t dozer: no tall spikes of dirt left standing, and none at the top of the blade",
            "Load a dump truck and drive off: the dirt in the bed sits in a mound and doesn't float or slosh",
            "Ping the map: a tall yellow column stands over the spot in the world",
            "Drive a forest road onto a bridge: it bends round onto the deck smoothly",
            "Host a friend while they doze: fewer short freezes than before",
            "Save a single-player and a multiplayer world with the same name: both stay in their lists",
            "Hook a trailer on the pickup, park across a steep hillside and Reposition it: the truck and trailer sit along the slope on their wheels and you can drive off",
            "Reposition the pickup and trailer facing up a steep hill: the trailer's wheels are on the ground behind it, not in the air or in the hill",
            "Reposition the pickup and trailer on bumpy country ground: the trailer isn't left hung up on a hump and rolls when you pull away",
            "Launch the jetboat off a trailer backed down a steep bank: it floats off, it doesn't fall through the ground",
            "Doze back and forth over your lot road: one pair of blue lines, not one per pass",
            "With a friend: one of you drives the jetboat on a river. The other sees it move, its nozzle turn and its wake",
            "Drive the jetboat across its own wake (or a friend's): the waves rock it",
            "Back the trailer with the boat on into a river: the boat floats off on its bow rope and the rope floats on the water. Untie it from the trailer's menu",
            "Bring the boat up behind the backed-in trailer, tie the bow rope on from the menu and pull out: the boat rides up the bunks and is strapped down",
            "Buy the jetboat and its trailer: tow the trailer to a river with the pickup, back it in, winch the boat on and launch it",
            "Drive the jetboat up a river: it gets on the plane, turns with the jet, backs up on the bucket and doesn't sink or flip",
            "Get out of the jetboat in the river: it stays tied off where you left it",
            "Two players: the host digs far from the friend; the friend's game doesn't stutter rebuilding that ground afterwards",
            "Push a big pile with the 22 t dozer: it stays smooth, no stutter",
            "Dig and dump for a while: dirt still settles and clods still land like before",
            "Doze into a bank: the cut dirt rolls up and over the blade and falls in front of it, again and again",
            "Dig or dump near you: the ground changes straight away, no lag",
            "Swing the bucket along the ground to spread dirt: it pushes clods, not just smooth ground",
            "Doze a full blade with the 22 t: it keeps going at full speed; pile on two or three blades' worth and it slows and struggles",
            "Doze on your own lot: the road shows as blue lines on the ground (no brown slabs), and they follow when you dig or fill there",
            "22 t dozer: doze on flat ground for a few minutes: never stuck, backs straight off a full blade, the blade's ends cut, and no dirt building up under the tracks",
            "Dozer: no sudden jump forward while pushing",
            "Dig across a dirt road: the dirt strip goes where you dug and blue lines show the road's edges; level it back and the strip returns",
            "Buy a full load of gravel in town and drive it to the mine: it stays in the bed, no jumping to one corner",
            "Doze and dig for a few minutes: no freezes of a second or so, and no regular stutter every second or two while digging",
            "Drive the pickup round after digging: noticeably smoother than before (no dropping into the 30s)",
            "Have a friend join your world: a loading screen with a moving bar, not a frozen screen, and everything right once it's gone",
            "Excavator over a truck: the dump marker sits where the load lands (nothing over the far side of the bed)",
            "Truck stuck in soft dug dirt with its wheels spinning: it pushes hard enough to get out of a dip it couldn't before, but still slides on a road if you floor it",
            "Pickup with a trailer: tip it over and reposition it: both come back upright together, on the ground where you were",
            "Haul truck: drive into a shallow ditch you dug (about half a metre deep) and stop, then drive out: it climbs out, loaded or empty",
            "Trucks: drive at a tall dug wall or a bank higher than the wheels: it still stops them, no driving up walls",
            "Dozer: make five or six passes into a small hill, blade a little down: no spikes of dirt, and the ground right round you keeps up (no steps where it didn't redraw)",
            "Dozer: drive up onto your own spoil heap until it stops: back off it (or drive down off it) and it goes",
            "Dozer: drive about over freshly pushed, slumping dirt: no getting stuck on nothing",
            "20 t excavator: dig a full bucket, then curl in and out a few times: no dirt comes out the back of the bucket",
            "20 t clean-up bucket: clean the bottom of a trench: it digs down, the ground doesn't cave in behind it or move without turning into clods",
            "Load a truck, drive it away a good way: the load keeps its clods, it doesn't turn into a smaller striped heap",
            "Excavator: dig a bucket in: the panel's % full matches how full it looks (100% is level to a little heaped)",
            "20 t excavator: pull the stick in through the ground: no pile or spikes of dirt build up behind the bucket, and it comes up near full",
            "20 t excavator at 0% resistance: dig and pull in past a full bucket: no pile or spikes of dirt build up behind the bucket",
            "Excavator at 0% resistance: dig hard with a full bucket: the machine still stays on its tracks",
            "Main menu: watch for a couple of minutes: the excavator stays level, its loads go in the truck, the truck fills and tips",
            "Multiplayer: a friend dumps a full bucket: you see it empty right away, not still full",
            "Excavator at 0% resistance: dig in hard with the boom down and curl: the machine stays on its tracks (it can tip a little)",
            "Excavator at 100% resistance: dig in hard: the ground still holds the bucket and can lift the machine, as before",
            "Multiplayer, 3 players: a friend dozes for a while: neither friend sees dirt spikes standing up that the host doesn't",
            "Get in a machine: the panel at the bottom left is more see-through, and Options, Game, Machine panel opacity changes it (0% no box at all)",
            "Dig hard into the ground with an excavator: no DIGGING TOO HARD bar comes up at the bottom. No keys listed at the top left, and the FPS counter (Options) shows there",
            "Accept a few jobs: the labels over the houses are see-through and smaller the further away they are",
            "Push a big heap with a dozer: the clods in front of the blade roll over and tumble, no shaking",
            "Push a full blade of dirt with the medium dozer: it keeps going at about 6 km/h, not a crawl",
            "Three players (one joining late): dig a deep trench and let its walls cave while a friend dozes and fills a bucket: everyone sees the same ground and the same load",
            "Multiplayer: buy or deliver a machine while friends are digging: it shows up for them straight away",
            "Multiplayer: no rivers going straight up into the sky on a friend's screen",
            "Tow a machine (look at it, F): if the menu needs more than one press, send Player.log from AppData/LocalLow/FPSBase/Down and Dirty",
            "Open the map (M) and click a red dot: the phone opens on that lot's Property page, and Buy works from there",
            "Push dirt with a dozer right up against the mountains at the edge of the map: no tall spikes stand up, it slumps",
            "Multiplayer: have a friend bulldoze a heap while you watch: no spikes on either screen",
            "Get a dozer or the grader sat on a ridge or the edge of a trench: hold forward and it slides off, no rocking back and forth",
            "Plug in two flight sticks and sit in an excavator: the left stick swings and runs the stick, the right one the boom and bucket, the left hat drives",
            "Settings > Controls > Change key bindings: bind something in the Sticks column, and try Swap stick 1 and stick 2",
            "Dig an excavator down into a hole with dirt piled round it, park it and look at it: Reposition and Call a tow truck both work, and it doesn't say it's buried",
            "Set the stick and curl resistance to 0%, then to 200%, and dig the same bite: at 0% the stick and curl go through the dirt much quicker, at 200% they crawl",
            "Open the dealer's Excavators tab: the 100 t is gone (5 t, 20 t, 20 t High & Wide and 50 t are there). A save with a 100 t in it still loads it",
            "Press an excavator's boom down into the ground with the dig resistance low: the machine stays steady, no jiggling",
            "Dig slowly with an excavator and the clean-up bucket: the dirt comes in over the cutting edge, none appears deep in the bucket",
            "Push a big pile with a dozer, lift the blade and drive forward: it goes straight away, the clods in front flow without shaking, and the frame rate holds",
            "Click a lot's dot on the map: your phone opens on that lot with its Buy button",
            "Dig with the 20 t, 50 t and 100 t, swing hard and stop: no clods show through the bucket's floor or sides, none jump about, and none pop into the bucket from the ground beside it",
            "If you have a Quest 3: turn on Play in a VR headset, start Quest Link, then start the game: it opens in the headset, and you can grab a cab's joystick with a grip",
            "Start a new world on a big map: the loading screen shows the title, a bar that keeps moving, the step under it and the time, in the menus' colours, and then the world",
            "Load a saved world, then leave to the menu: the same loading bar both ways",
            "Drive a truck and look out to the side: the arrow on the minimap and on the map (M) still points the way the truck faces",
            "Open the map (M): the machines show as pictures of themselves in their own colours, and Tow to me, Tow... and Flip for every machine fit on the screen without scrolling",
            "Pick Tow... on a machine and click the map: the cost and Tow it there show beside the map",
            "Point at a red dot on the map: its price, size and what it has show up. Your own land is named on the map and shows on the compass",
            "With a friend: right-click the map to ping a spot. They see it on their map, minimap and compass, and right-clicking it again clears it",
            "Sit in an excavator and look at the cab screen: the 360 view shows the machine from above beside the rear camera, turning with the cab as you swing. Switch it off and on from the screen's Mode page",
            "Dig a full bucket with the 5 t excavator, swing and tip it: the frame rate should stay close to what it is standing still, and the machine should not tip or rock differently from before",
            "Fill a truck or trailer and drive off: it should feel as heavy as before, and lighter again once tipped",
            "Stand on the highest hill looking over the rivers, then walk along a river: no long freezes, and the water still flows, fills holes and washes dirt as before",
            "Drive a dozer up onto a ridge of loose dirt until it sits on its belly with its tracks clear: it sinks down onto its tracks and drives off",
            "Heap dirt along a dozer's tracks, then under one track: it still drives, backs up and turns",
            "Swing an excavator's counterweight into a bank: it hits the dirt where you see the steel touch, not before",
            "Dig and dump with each excavator and loader: the dirt sits right down on the bucket's floor and plates, with no gap",
            "Drop a bucket off the quick hitch onto the ground: it lies on its steel, not floating or sunk in",
            "Run several machines on the site at once: the frame rate is as smooth as in Update 103",
            "Dig slowly with a loader and watch the bucket's mouth: the clods come in over the cutting edge; none appear further back in the bucket",
            "Fill an excavator bucket, stop and let the load settle: the fill meter reads about what you see in the bucket",
            "Swing a full bucket, stop hard, then start to dump: the clods ride still in the bucket, none shake or show through its side",
            "Multiplayer: dig with the 100 t while your friend watches: the load sits in your bucket on their screen, and when you dump it the bucket is empty for them too",
            "Multiplayer: dig hard with a big excavator while your friend drives around: you each see the other move with no seconds-long lag",
            "In the pause menu's Game tab (or the cab screen), turn the excavator's digging resistance down and dig: the arm slows less in the dirt and the bucket fills sooner. Turn it up and it digs harder",
            "Multiplayer: let your excavator's chain down (H): your friend sees it hang from the bucket and swing. Stow it: it reels up on their screen",
            "Multiplayer: in the 20 t or bigger, raise and lower the front blade: your friend sees it move",
            "In the 20 t, lower the blade, save and load: it's still down",
            "Multiplayer: walk far away from your friend's running truck: its sound fades out and is gone, not heard faintly from across the map",
            "Unhitch a trailer, wind its jack up high and back the truck under it: hitch it: it tips down onto the hitch, no jump or flip",
            "Park a truck and trailer on a slope or bumpy ground and Reposition the truck: the trailer is set down behind it on its wheels and stays put",
            "Hold the bucket flat, mouth up, and pull the stick in with the teeth just in the ground: it skims a layer of dirt into the bucket",
            "With a little dirt in the flat bucket, slam the stick the other way: the arm stops at once and the dirt flies out toward the machine. Ease off gently instead and it stays in",
            "Unload the clean-up bucket from the excavator's menu: it's set down on the ground in front of the machine",
            "Press the quick-hitch key: the bucket drops off the hitch onto the ground, and the machine can't dig with no bucket on",
            "Line the open hitch up over the other bucket and press the key: it locks on, and you dig with it",
            "Store the old bucket from the menu: it's gone from the ground and listed as carried. Save and load: buckets stay where they were",
            "Sink the bucket deep and curl: it curls in slowly but gets there, without sticking. Skim the grass off with the stick: it goes at nearly full speed",
            "Dig a bite and lift it: the dirt is in the bucket, not left lying beside the cut",
            "Tip a load out and watch it slide and fall: no jumps or jitter, at any frame rate",
            "Pull a flat bucket in with a little dirt, stop hard and push back out: the dirt flies out. Ease off gently: it stays",
            "Chain the 20 t onto the 10 t gooseneck: the trailer sinks on its springs. Chain the 5 t onto the tilt trailer: it sinks a little",
            "Tow the bowser to the fuel pump: it's parked on the ground, not on the pump's roof",
            "Set the water range and how far the ground's dig-able to the most and drive fast across the country: no hitches as new ground and water come in",
            "Play past an autosave (a note says Autosaved): no freeze. Quit and load: everything's as it was",
            "Dig a full bucket with the 20 t and look in from the side: the dirt goes right to the back wall, nothing hangs under the bucket",
            "Swing a full bucket hard and stop: no clods come through the sides of the bucket",
            "Half fill a bucket, tip it forward a little and jerk the stick back and forth: loose dirt comes out",
            "Dig wet ground or clay and dry dirt: the wet and the clay clods hold together more",
            "Curl a heaped bucket right in: the top of the heap runs out over the back. Ease off the curl: it stays",
            "Let the game auto save while you swing a full bucket: the dirt is still in it afterwards",
            "Load the 20 t excavator onto the 10 t gooseneck trailer: it goes on, and the trailer says it's overloaded",
            "Fill the 10 t dump truck level with its sides: it reads about 100 %",
            "In each excavator, press X (pad Y) with the bucket empty and lifted: the clean-up bucket goes on. With dirt in it, it says to empty it first. Save and load with it on",
            "Swivel the 22 t and 66.5 t dozer blades with G and H or the pad bumpers",
            "Drive a dozer and the 10 t truck on the highway: no dirt flies up. Then on dirt: dirt flies",
            "Sit in each excavator and look down: no foot levers, no second copy of the joysticks",
            "Drive the Compact Track Loader: its tracks move and the hubs turn with them",
            "Visit a lot at the map's edge: its ground is clear, with the mountain or cliff rising behind it",
            "Drive to each end of the highway: you reach a tunnel with a Coming Soon sign and can't get through. Drive over the bridges near the ends: you don't fall through",
            "Pull the stick in with the digging bucket in the ground: it takes a couple of seconds to fill, and the arm slows in a hard bite",
            "Curl the bucket in a hard bite: it curls through faster than the stick pulls",
            "Scrape topsoil with the clean-up bucket: the strip behind it is smooth and the dirt scoops up light",
            "Push or pull a big heap toward the machine: no clods shoot up out of it",
            "Fit the gooseneck ball in the 3/4 t's box: the tailgate comes off and lies strapped down in the box. Hitch the gooseneck trailer: nothing runs through the tailgate. Take the ball out: the tailgate is hung again",
            "Back up with the gooseneck trailer on, steering hard over: the trailer starts to turn right away. On the road at speed it still doesn't sway",
            "Lay 3 culvert pipes end to end in a creek and bump them hard with a bucket: they don't move, and none falls through the ground. The chain still lifts them",
            "Look through an empty culvert pipe: it's hollow. Fill a road over the middle of a culvert in a creek: you see the water run through the pipe and out of the low end",
            "Dig with the 20 t and the 5 t, through loose heaps too: the bucket keeps cutting until it's really full",
            "Raise the boom all the way on each new excavator: it goes about 10 degrees higher than before and the cylinders look right",
            "Sit in each new excavator and look down: your legs are level, feet flat on the floor, nothing going through the levers",
            "Pick up the controller: the hints bottom left switch to controller buttons. Touch the keyboard or mouse: back to keys",
            "Load a world, start a new one, and leave to the main menu: the loading screen comes up at once, no frozen menu first",
            "Tilt the tilt-deck trailer's deck down: its back edge comes down to the ground and a skid steer drives on",
            "Dig a deep narrow pit between a hired driver's truck and where it dumps, then send it: it drives round the pit, not into it",
            "Drive from the gold field toward town: where the two roads meet it's one smooth road with a curve, no square end, corner or kink in the lines",
            "Settings, Graphics: move Rocks simulated out to down to 15 m and up to 80 m: rocks you pushed stay where you left them either way, and far ones only roll once you're that near",
            "Dig with an excavator on dry ground: dust comes up where the teeth bite, and a puff where the dumped dirt lands",
            "Push dirt with a dozer or grader blade: dust comes off the blade's edge, less on wet ground",
            "Hire a driver, set its dump and parking spots, save, quit and load: the driver is still on that truck with the same spots, waiting to be sent again",
            "Sit a 50 t or 100 t in a pit you dug and swing the counterweight hard into the bank: the swing stalls, then shears the bank away, and the machine stays level",
            "Dig and dump with the 20 t a few times: no clods stay stuck up by the bucket's hinge after a dump",
            "Load your biggest save and stand by the creek: the frame rate is clearly higher than before, and digging no longer drags it down as far",
            "Dig for a few minutes on a big save: no half-second freezes",
            "With vsync on, dig hard: the frame rate drops a little at a time, not straight to half",
            "Phone, Drivers: hire a driver for a dump truck ($250), pick a dump spot and a parking spot on the map, load it and send it: it drives there, tips, and parks",
            "Send a hired truck with pay dirt to the wash plant: it backs up the ramp and tips into the hopper",
            "Send a hired truck to fetch gravel from the landscape supply: it comes back loaded and tips at your spot",
            "Park a machine in a hired truck's way: after a few seconds it backs off and goes round",
            "At the dealer the excavators are 5 t, 20 t, 50 t, 100 t and the high and wide 20 t",
            "Pick a different colour before buying a machine: it arrives in that paint (the orange has a bush bar)",
            "At night, get in a machine: the lights come on from its real lamps; N turns them off and on",
            "Lift the bucket in front of the lights: it casts a shadow, and so does dirt you dump through the beams",
            "Brake and the brake lights come on; back up and the reverse lights do",
            "Excavator: work the thumb and the front blade (E and Q) on each size",
            "Dozer: tilt the blade (R and T): the low end cuts deeper",
            "Cut a road along the side of a hill with a dozer, then take more off the bank: the blade cuts in, the dozer doesn't climb onto the bank",
            "Press a flat bucket on the ground with an excavator: the machine lifts, and you can swing or pull yourself on it",
            "Reach right out with a full bucket: you feel the machine lean that way",
            "Drive a loader, a skid steer and a dozer into a pile: each one slows and pushes back",
            "Wheel loader: drive into a heap, curl the bucket back and lift it: the front wheels stay down and the load stays in",
            "Dig a full bucket with a new excavator and open it over a truck with the stick reached out: the bucket empties completely and the dirt lands where the marker shows",
            "Carry a full bucket curled in with the boom up high and the stick out: the load stays in on the way to the truck",
            "Walk off, come back to a field of rocks: none pop up or jump; push one with a machine and it stays where you left it after a save and load",
            "Dump loose dirt in fast water: you see bits washing off and drifting downstream, and dirt builds up where the water slows",
            "Jump in a creek, then drive a dozer through it: your splash is small, the dozer's is big, and they follow the water",
            "Drive over loose dirt: dirt and dust kick up behind the tracks or tyres",
            "Walk up the side of a dirt heap or a dug bank: you get up it",
            "Sit in each cab in first person: hands on the levers, feet on the pedals",
            "The town's streets and the road to town have lines, and the road carries on across the field to the heavy yard",
            "Multiplayer: switch your machine's lights off and on: your friend sees it",
            "Multiplayer: get out the metal detector: your friend sees it in your hand",
            "Multiplayer: stand by a friend as they dump a full bucket from up high: you hear the dirt land",
            "Multiplayer: load a friend's parked, empty truck with your excavator: both of you see the load grow straight away",
            "Multiplayer: a friend watching your machine drive sees its dirt and dust; a hired truck shows its lights and sounds like it's running",
            "Fill the excavator's bucket and tip it out slowly: the dirt starts to slide and pours, it doesn't all let go with a pop",
            "Swing and curl with a heaped bucket: the dirt on it rides smoothly, no shaking",
            "Buy culvert pipe at the block yard: 24 inch and 36 inch sections are on the list",
            "Lay three or four culvert sections end to end in a creek bed and look at one: it says how much water is running through",
            "Fill a dirt road over the middle of the culvert, leaving the ends clear: the creek runs through and the road stays dry on top",
            "Bury one end of the culvert: the water stops, and the pipe says an end's buried",
            "Build a dam of plain dirt across a creek: once the water runs over the top it cuts through and washes out",
            "Build the same dam with gravel mixed in (a quarter or more): the water runs over it and it holds",
            "Knock a tree down and dump dirt along it: it stays where it lies and goes under, it doesn't float up",
            "Bury a tree with branches on: the branches under the dirt are pressed flat, the ones sticking out stay up",
            "Dig a buried tree out again: once most of the trunk is clear you can push it or pick it up with the thumb",
            "Knock a tree over and look at its roots: the root ball is about a metre across, with a smaller hole",
            "In the line truck, press R with the boom still stowed: it won't dig, and says to swing the boom out",
            "Swing the line truck's boom out to the side and press R: the pole goes in clear of the truck and you can drive away",
            "Drop the water truck's hose in water and suck in: the water swirls down into the hose end",
            "Pump a small pond for a while: its water level goes down",
            "Stand on the highway and look along it while moving the camera: the lines stay solid, no flicker or dots far off",
            "Dig a long trench with the 50 t excavator: the frame rate holds up while the bucket's in the dirt",
            "Bunny hop or drive flat out across the open country: the frame rate holds, no stutters as new ground comes in",
            "Buy the water truck: get out and look at the pump panel at the back on the right side",
            "Take the hose off the reel and walk it to a creek; drop it in the water and set the pump to suck in: the tank fills",
            "Set the pump to pump out with the hose on the ground: water comes out the end, and the tank goes down",
            "Put one water truck's hose in another's hatch: it sucks the water across, or pumps it across",
            "Free-wheel the reel and walk the hose out, then lock it and walk on: it pulls out of your hands; retract winds it back in",
            "Buy the line truck: park near the highway, swing the boom out and press R: it digs, then stands a pole in",
            "A pole set near the highway's power line gets wired to it; set another one up to 70 m on and it's wired too",
            "Set a pole far from any line: it says it isn't wired and how far off the line is",
            "R with the boom tip over a pole pulls it back onto the rack; buy more poles from the truck's menu",
            "Try to drive the line truck with the boom out: it won't go until it's stowed",
            "Lean on a tree with the 10 t truck from a stop: it stays standing. Hit one at 40 km/h: it goes over and you get knocked off line",
            "Tip a dump truck with the tailgate unlatched: the gate swings out slowly and hangs straight down; latched it stays shut",
            "Push the excavator's bucket down into the dirt and curl: it curls right in and comes up full",
            "Swing with a heaped bucket and stop hard: the dirt stays on the bucket",
            "Push a big country rock with a small excavator (it won't move) and with the 150 t shovel (it does)",
            "Drive the forest roads: no gaps at the bridges, no zig-zags up the hills, branches meet cleanly, no grass in the dirt",
            "Look down the highway: the painted lines are solid lines into the distance, no flicker",
            "Look at the cab screen in a few machines: a black edge, on a black mount on the dash",
            "Start a new generated map and drive off the highway down a forest road: it runs to a lot's edge and the For Sale sign stands beside it",
            "Drive a forest road in the 3/4 ton: no trees or rocks on it, and it's not too steep to climb",
            "Look at the map (M): the forest roads show as light brown tracks",
            "Open the phone's Property page and pick a lot: a picture from above with its edges in blue, and what's for and against it",
            "On a lot's page, press Show property lines: a blue line on the ground round its edges; press again to hide it",
            "The compass at the top doesn't show the lots any more",
            "Rest an excavator's belly on a hump of dirt and drive: it squashes the hump and drives off",
            "Swing the back of an excavator into a bank: it stalls with a little stick, and full stick shoves through",
            "Drive a machine into a river bed: the bigger stones get shoved about, and you can dig them out and load them",
            "Dig near a river: no blue water showing on dirt that's higher than the water",
            "Run, and drive something fast, across the open country (away from the mine): no stutters as you go into new ground",
            "Out in the country, dig a ditch somewhere you've just driven to: it digs, and the grass and rock faces are where they should be",
            "With a friend: they dig and dump into your truck. On your game it's clods in the box straight away, and on theirs too",
            "Dig with the 70 t until the bucket's full and keep curling and dragging in the bank: the frame rate stays up",
            "Dig with a full bucket away from the mine, then look in the mine: no new heap of dirt appeared there",
            "Dig on the line between two pieces of the countryside: no stutter",
            "Fill a bucket in the bank and curl it in: it comes round freely, no heavy drag",
            "Dig with the 70 t and swing away while still curling in: the clods ride in the bucket, no jitter",
            "Park a dump truck beside the excavator and load it: clods in its box from the first bucket, not a smooth heap",
            "Dig a full bucket and tip it out: it all pours out, none left sitting inside",
            "Host a game, dig a big heap of clods and walk round it: the frame rate holds up while they turn back into ground",
            "Drive the 70 t's arm straight down into the ground: it stalls against it, no hole full of clods",
            "Look at a full bucket from behind and the side: no clods showing through the steel, none sitting in the air beside it",
            "Dig with the teeth: dirt goes between them",
            "Push clods with a loader and a dozer: they move off the bucket and blade where you see them, not off thin air",
            "Run the skid steer flat out into a pile: it slows, fills, and stops at the pile",
            "Run a wheel loader into a pile: the same",
            "Walk out in the country: knock a tree over and shove a rock",
            "Knock over a few trees: they go down whole, nothing flies off",
            "Save with a country tree knocked down, load: it's still down",
            "Multiplayer: knock over a tree out in the country: your friend sees it fall",
            "Drive the 30 t wheel loader through the river: a few splashes, no lag",
            "Walk to the edge of a generated map by a river: no water column",
            "Load a little dump truck out in the country: clods in its box, not a smooth heap",
            "Drive the highway's bends on a generated map: no grass through the road",
            "Fill the 150 t's bucket with a long drag: it comes up heaped, not a quarter full",
            "Overfill a bucket and lift it: the extra rolls off over the sides as it comes up, then the heap rides the swing",
            "Dig with any excavator: fewer clods are left lying round the hole for what goes in the bucket",
            "Shove a full bucket on through a heap of clods: the arm slows as it pushes, but digging into fresh ground doesn't feel sluggish",
            "Multiplayer: your friend digs and dumps with the 70 t: no columns of clods hanging in the air, and the dumped clods turn into ground on your screen when they do on theirs",
            "Multiplayer: dig with your own excavator next to your friend's machine: your clods don't fly about",
            "Multiplayer: your friend pushes a big heap over with a dozer or excavator: it moves, and doesn't cave in and build itself back up",
            "Multiplayer: dig together for 10+ minutes: things your friend does still show up on your game straight away (no growing delay)",
            "Multiplayer: your friend fills an excavator bucket and holds it up: the clods in it on your screen are the same as on theirs (compare with a screenshot each)",
            "Multiplayer: your friend swings and dumps the bucket: the clods fall and land the same way on both screens, and no extra clods appear",
            "Multiplayer: your friend dumps into a truck box: the load in the box looks the same on both screens",
            "Multiplayer: your friend pushes dirt with a dozer: the clods rolling off the blade are the same on both screens",
            "Multiplayer: dig with the excavator yourself with a friend in the game: the bucket's load is grains, as in single player",
            "Multiplayer: have your friend dig out in the country and by a river: no spiky towers come up anywhere, and their holes are where they dug them",
            "Multiplayer: push dirt with a dozer while your friend watches: no big round blob builds up in front of the blade on their screen",
            "Multiplayer: your friend digs far off from you; then go over there: their digging is all there and the game didn't stutter while they dug",
            "Multiplayer: dam a river; your friend (far off) sees the water backed up behind the dam and the river dry below it on the map",
            "Multiplayer: dig a ditch off a river and let it fill; your friend walks over: the ditch is full on their game too",
            "Drive an excavator well away from the mine (a field, a river bank) and dig: it digs as easily as in the mine and doesn't rear up off its tracks",
            "Dig at a river's edge and on its bank with the 20 t: full buckets, as in the mine",
            "Dig out in the country with a dozer and a loader too: they cut in as in the mine",
            "Lift a full bucket and slowly uncurl it: the dirt starts to slide out at the front and pours over the lip, no sudden drop of the whole load",
            "Swing a full bucket round curled in: the load still stays in it",
            "Dump a bucket of dirt from up high: the clods fall smoothly at full speed, no jitter or slow motion",
            "Options, Graphics: set Running water out to 108 m by a river: the water runs further off; set it to 36 m: the frame rate goes up and the water near you still runs",
            "Dam a river, then change Running water out to: the dam's water stays backed up",
            "Options, Graphics: set Dig-able ground out to 160 m, drive out and dig a long way off; then set it to 40 m and see the frame rate go up",
            "Play on a big generated map for a while with the FPS showing (Options): it should be noticeably higher than before this update",
            "Walk along a river: the frame rate stays up, and the water still runs, backs up behind a dam and fills a ditch",
            "Save by a river and load it again: the water's as you left it",
            "Get in a dozer: a stack on its hood smokes a thin grey haze at idle; rev it and drive: bigger, darker puffs, faster",
            "Get in a wheel loader, a skid steer and the grader: each has an exhaust pipe and smoke that follows the revs",
            "Look at a semi truck: two stacks up the back of the cab, both smoking",
            "Look at the back of the pickup with the engine running: a little smoke out of the tailpipe",
            "Dig with the 20 t excavator: smoke still goes black when it digs hard, and the frame rate holds while digging",
            "Open the map (M) after digging somewhere: the dug ground shows on it within a few seconds",
            "Start a new generated map and press M straight away: the map fills in over a few seconds and the game doesn't stutter",
            "Drive round a new big map for a few minutes: no floating trees or rocks anywhere",
            "Drive along the highway round its bends: no thin green lines or gaps across the road",
            "Dig with the dozer out in the country (by a river): it cuts smoothly, with no jolts every so often",
            "Dig with an excavator by a river: as easy as in the mine",
            "Walk up to a steep rocky face: still rock and gravel up close, no grass on it; dig it: gravel",
            "Look at a river's edge: no grass sticking up through the water",
            "Walk into a river: rings spread out round you; drive a machine through: rings and spray",
            "Dump a load of dirt into a river: it splashes",
            "Open the phone's Property page: lots of all sizes, in acres, all different prices",
            "Walk up to a red For Sale sign: price, acres and lot number on it; press E with the money: it's yours",
            "Find a green Crown Land sign: can't buy it; try digging inside it: you can't",
            "Load a save from before this update where you'd bought land: you still own land there (or got your money back)",
            "Stand by a river on a generated map: the water's moving downstream (the flecks on top drift that way)",
            "Push a dirt dam right across a river: over a few minutes the water rises behind it and the river below goes dry",
            "Dig a ditch out from a river, deeper than the water: water runs into the ditch",
            "Dam a river, drive far away, come back: still dammed and high; save, load: still the same",
            "Look at a river bed in the shallows: stones and gravel, not grass; dig into it: gravel",
            "Find a creek coming down a hill or mountain valley and follow it down: it runs into a river",
            "Drive along beside a river for a while: no stutter, no gaps or steps in the water as you go",
            "Start a new generated world (Size 1.8 x 1.8 km): open the map (M); it's the big square with the mine in the middle",
            "Drive the highway all the way north and all the way south: no gaps or steps in the road, a bridge over each river",
            "Drive out to a far corner of the big map: hills, trees and grass all the way, no holes or lines where the land pieces join",
            "On the big map, look for land for sale far from town and buy a lot",
            "Load a world saved before this update: same map as before, the small size",
            "Host a big map and have a friend join: they get the same big map",
            "Drive an excavator out onto the hills away from the mine and dig a long ditch: it digs like the mine's dirt, and the ditch has no steps or lines in it",
            "Dig out in the country, drive far away, come back: the hole's still there; save and load: still there",
            "Out in the country, try to dig under a road, a tree or a rock: you can't",
            "Dump a truck load of dirt out in the country: it piles up properly and stays",
            "Walk and drive round the country for a while: no stutter or bare patches where new ground is made round you",
            "Walk or drive from the mine to town: grass the whole way, as thick on the hills as on the dig ground",
            "Look along the edge of the mine's dig ground and of the town: no brown line, no step and no gap where they meet the hills",
            "Out in the country, no grass sticking up through the road to town, the highway, rivers or buildings",
            "Dig a full bucket with the excavator and swing it round fast, then back: the dirt sits still in the bucket and none falls out until you dump it",
            "Load the 10 t dump truck full and drive it flat out, brake hard, and drive on far away: the load stays in the box the whole time",
            "With the thumb, pinch a rock against the bucket and lift it, including one that's half buried",
            "Park an excavator across a hill and push the blade down: it doesn't turn or slide",
            "Drive into town: the fuel station is at the edge of town where the road comes in, and you can refuel at either pump under the canopy",
            "Sell gold at the brick assay office at the south end of East Ave",
            "Buy a small machine: it waits on the dealer's lot at the north end of East Ave; a big one still goes to the heavy yard",
            "The old grey concrete yard out by the claim is gone, and nothing is left floating or buried there",
            "Buy gravel at the landscape supply, now at the north end of West Ave",
            "Drive round town: no grass or dirt showing through the roads, walks or the shop lots",
            "Start a new world with Generate the map on: try a few seeds and the Hills, Cliffs, Mountains and Rivers settings; each looks different and the same seed comes out the same",
            "On a generated map your claim, the stores, the road east and the town are just as before, with nothing buried or floating",
            "Drive the highway end to end: it's smooth, crosses rivers on bridges, and the power line runs along it",
            "Phone, Property tab: lots for sale with their prices; buy one and its sign turns green with orange stakes at the corners",
            "On land you own, drive a dozer or the grader in from the highway with the blade down: a dirt road appears and the lot's value goes up",
            "Save and load a generated world: same map, your land and its road are still yours",
            "Host a generated world: a friend who joins gets the same map and sees the lots you bought",
            "Back a loaded dump truck up a loose dirt ramp: it climbs, and the springs visibly squat with the load and move over bumps",
            "Drive the 3/4-ton over rough ground: the wheels move up and down and stay on the ground",
            "Doze a road through fresh dirt, then drive each excavator and the dozers up it: none of them get stuck on their belly",
            "Sit in the 5 t excavator with the boom up: the cab screen is on the left and nothing blocks it",
            "Excavator: push the bucket straight down into the ground; it hardly cuts. Drag the bucket curled up across the ground; it doesn't fill",
            "Swing a full excavator bucket back and forth: the clods ride smoothly in it and only a little spills",
            "Dump the bucket and swing straight back: the dirt falls out right away, not when you stop",
            "Dig a trench and pull the bucket out of it: the dirt stays in the bucket instead of flying out over the machine",
            "The tracks on the excavators and dozers are silver-grey steel",
            "Look at each semi's lowboy, the 95 t especially: it looks like a real heavy-haul trailer, the flip axle trails behind, and the 90 t excavator still fits and hauls",
            "The old pads, ramps, walls and little base near spawn are gone from the map",
            "Main menu: the rows down the left light up (amber bar) when you point at them, and Single Player, Multiplayer, Options, Dev Blog and Quit all work",
            "Multiplayer menu: host a new world, host a saved world, delete one (it asks again), and Invite / Join a friend",
            "Options: every switch, slider and choice on all four tabs changes its setting and keeps it after a restart; the X and Esc go back",
            "Pause menu and key bindings: the new look; save, resume, main menu and rebinding a key still work",
            "Excavator and loader: no bucket bar or BUCKET FULL message; keep digging and the bucket heaps up until dirt spills over the sides",
            "Dig with any excavator: the dirt looks like lumpy clods (not flat chips), and the bucket still cuts in and scoops it up",
            "Dump an excavator bucket of grains into a truck: they stay grains in the box (not clods)",
            "Tip a truck with dirt only in the front of the box: it holds, then breaks loose, slides back fast and shoots out past the tailgate",
            "25 t and 50 t articulated haulers: the tailgate lifts clear as the box tips, and the box empties",
            "Drive a loaded truck off the dig site and back: a heap while away, grains again when you tip it on the dig site",
            "150 t shovel: dig and dump a full bucket: no big lag, and the dirt falls smoothly (no jumping)",
            "Grains sit in the bucket, not floating above it, and feel less sticky",
            "In any machine press Tab (controller: hold R3): you look at the cab screen; change pages and settings with the mouse and with the controller",
            "Cab screen Sensitivity: turn a function up and it moves quicker. Mode: Eco is slower, Power is quicker",
            "Drive in the cab view: the cab screen shows the rear camera",
            "Cab screen Stats: the temps warm up as you run and the hours count; save and load keeps the hours",
            "Dig with an excavator: the dirt is grains without turning anything on (there's no grain setting in Settings any more)",
            "Tip a full bucket right out: every grain pours out, none stay stuck between the side plates",
            "Pour a bucket of grains on the ground right beside the excavator and stay sat there: the heap settles back into ground",
            "Excavator sound: idle, then rev and dig hard: the revs drop, the hydraulics whine higher and the relief valve squeals when you're stalled",
            "Excavator smoke: thin grey at idle, black and puffing fast under a hard dig",
            "Take a deep bite into the ground: the stick and bucket slow right down; a thin bite goes faster",
            "Look over an excavator: rollers on top of the tracks, the stack, air cleaner, grille, mirror and handrail",
            "Multiplayer world on your own: the excavators dig grains; with a friend in, they dig the old way",
            "Grain dirt (Settings, Game): dig with an excavator and the dirt is grains that pile and slide; curl the bucket in, lift, and it keeps its load",
            "Grain dirt: swing round and tip the bucket out: it pours out and the heap turns back into ground where it lands",
            "Grain dirt: dump a bucket of grains into a truck's bed, then into the wash plant's hopper: it goes in as their load",
            "Grain dirt: turn it off again in Settings and the excavators dig the usual way",
            "Grain dirt: drive a dozer into a heap the excavator just dumped: the blade shoves the grains along, they don't pass through it",
            "Grain dirt: save with a full bucket, load the save: the bucket still has its load",
            "Dig with an excavator and watch the bucket's mouth: the dirt it cuts rides in over the lip as the bucket comes on under it, it doesn't pop up inside the bucket",
            "Dig a full bucket and lift out without curling: some of what was still on the lip falls off; curl first and it goes in",
            "Excavator thumb (20 t to 90 t): Q and E fold it up and bring it down; curl the bucket onto it and they meet without passing through",
            "Thumb: bring it down past a rock, curl the bucket round it, and the rock is gripped; lift and swing and it stays in the jaws; open the thumb and it drops",
            "Thumb: grab a fallen tree the same way and carry it about",
            "Multiplayer: your friend sees your thumb move, and the rock or log you hold go with it",
            "Dig the bucket down into the ground and swing: it only creeps (and groans) until you lift it out",
            "Swing the bucket through loose dirt: no clods shoot out across the ground",
            "Multiplayer: knock a rock rolling, your friend sees it stop in the same place",
            "Multiplayer: drive up to a rock your friend moved and push it: it moves for both of you",
            "Multiplayer: knock a tree down, your friend sees it fall and lie the same way",
            "Multiplayer: join a world where trees are already knocked down: they're down for you too",
            "Watch the main menu for a few minutes: no spike of dirt stands up where the dozer meets the digger",
            "Drive a dozer into a tree in the dig field: it leans, then the roots give and it falls",
            "Watch a tree land: some branches snap off, and it dents the ground where it falls",
            "Push and drag a fallen tree about with a machine: it ploughs the dirt",
            "Dig the ground out from under a tree: it falls into the hole",
            "Knock a tree down, save, then load: it's still lying where it fell",
            "Host a multiplayer world, close the game with Alt+F4, start again: the world is still in the Multiplayer list",
            "Find a loose rock in the dig field: drag an excavator bucket in under it and curl, it rolls in over the lip",
            "Lift and swing with a rock in the bucket: it rides along; tip the bucket too far or swing hard and it slides out",
            "Balance a big boulder on top of a bucket that it's too big to fit in, then set it down",
            "Tip a rock from the bucket into a truck bed, and push a big boulder about with a dozer",
            "Rocks and boulders lying about the hills round the field stay put until you knock them",
            "Dig with an excavator: the dirt comes off the teeth as clods and rolls in over the lip, it doesn't just appear in the bucket",
            "Curl the bucket early or lift away mid-cut: some clods are left lying in front, scoop them up on the next pass",
            "Press a bucket down flat into loose dirt and wiggle it: dirt it shoves aside beside the bucket doesn't end up in it",
            "Dig and dump a lot with the 150 t: no field of thin dirt spikes by the heap, even for a moment",
            "Empty 3/4-ton in 4-high: drive up a freshly dozed loose road on a hill, no 4-low needed",
            "Floor a truck against a bank it can't climb: the tyres spin in the dirt instead of standing still",
            "Bog a dozer down pushing a huge heap: its tracks keep turning, slipping, even though it's stopped",
            "Dig with any excavator and pull the bucket in towards you: no tall spikes of dirt, what it shoves comes off as clods",
            "Tip out a full bucket on the 150 t shovel: the clods fall out as big as they were and the same colour",
            "Press a big excavator's bucket flat into loose dirt with the boom until the machine lifts, then nudge the stick: the bucket only takes a little, it doesn't fill up by itself",
            "Push a huge heap with the Mining Dozer: lots of small clods, and the game stays smooth",
            "Walk around for a minute with the test list showing: no little hitch every second (the lag log shows only a few memory clean-ups)",
            "Cut a road across a side hill with a dozer: the dirt off the low end of the blade stops just below it and builds the edge up, it doesn't run down the hill",
            "Push a really big heap with a dozer for a while: the dirt in front of the heap stays clods, the ground ahead doesn't rise up by itself",
            "Switch graphics quality from Ultra to Very Low: the picture gets softer and the frame rate goes up (shown in the corner or the lag log)",
            "Dig a few bites with the Heavy Excavator 50 t and look at the hole: no thin stumps of ground left standing between where the teeth went in",
            "With the game running slow (lots going on), crack a full truck's tailgate a quarter open and drive: the gravel strip is still even, with no gaps",
            "Park an empty truck in the dig field and pour or push dirt all round it: it banks up against the tyres and the truck doesn't rise up on the pile",
            "Backfill dirt all round a parked truck until it's buried, then dig one side clear: it can drive out that way",
            "Buy a truck and have it delivered to the dig field: it can be driven straight away, it's never stuck as buried",
            "Drive slowly with the tailgate cracked open: the gravel strip is even, no lumps with gaps between",
            "Tip a truck with a trailer over and Reposition it: both end up on level ground, the trailer upright behind",
            "Dump an excavator bucket into a truck bed slowly, then quickly: the clods flow out of the bucket's lip and settle in the bed without jumping",
            "Tip a loaded truck bed: the dirt runs out of the tailgate along its width, no burst from one spot",
            "Cut with a dozer blade down: clods come off the face with the blade, not flying ahead of it",
            "Dump a bucket on the ground and watch it land: the heap grows smoothly instead of popping up",
            "Tip a bucket of clay and one of sand: the clay hangs on to a steeper tip before it pours",
            "Dig a hole deeper than about 3 m: its walls and floor go wet, slump more and grip less",
            "Fill a truck with the same digging as before: it fills about a quarter sooner (dirt swells out of the bank)",
            "Park a dozer facing up a steep ramp: it holds still",
            "Drive a dozer in with the blade down: it cuts to depth and slows with the heap, without bouncing",
            "Run, jump and strafe around on foot in a busy save: no more slowing down and speeding up",
            "Push a big heap with a dozer, blade down: it slows right down as the heap grows, then picks up when you drop it",
            "Drive a dozer at a steep bank or ramp: one it could climb before may now be too steep, and loose ground grips less than firm",
            "Pull away in a semi with a heavy machine on the lowboy, then empty: loaded is much slower to get going",
            "Drive a pickup through loose fill: it still gets through, a little slower than on firm ground",
            "Drive the excavator, loader and grader around as usual: top speed on firm ground feels the same as before",
            "Drive a haul truck slowly along the edge of the wash plant deck with a tyre half over: it stays up, and the tyre sits on the edge",
            "Play a laggy save (like TJ) for a few minutes: the game feels a bit smoother, and Player.log has [Lag] lines",
            "Back a haul truck onto the wash plant deck with one side's tyres half over the edge: it stays up",
            "Refill the wash plant generator: it needs a tidy tank or fuel trailer parked near the plant, and costs nothing",
            "Lower the excavator chain near some blocks: the one the hook will take turns green",
            "Set a block down on its own, then push it with a dozer or the bucket: it moves. Snap one into a wall and push it: it holds",
            "Try to snap a block beside one on the second course, out past the course below: it won't snap there",
            "Chain a block down on a trailer, then hook it from the excavator cab: it comes off the trailer without unchaining it by hand",
            "Dump a bucket from high up: the dirt thuds into the ground where it lands instead of bouncing about",
            "Dump a bucket on a slope or the side of a pile: it stays there instead of rolling down",
            "Add the game to Steam (Games > Add a Non-Steam Game), start it from Steam, press Shift+Tab: the Steam overlay opens",
            "Look out of a cab: the glass is clear, not blue",
            "20, 50 or 90 t excavator: dig a trench, then pull a full bucket in along it: the heap comes towards you and the trench behind the bucket stays clean",
            "Esc > Settings > Game: turn the excavator's swing sensitivity down and the bucket up: swing is slow and fine, the curl quick",
            "Articulated hauler or wheel loader: steer hard and drive into a wall or pile: the front hits where the model's front is; the tyre tracks follow the tyres round the turn",
            "Drive the pickup, a dump truck and the concrete truck round a corner at speed: they turn in, and only slide if you really push it",
            "Drive a truck through a dip or over a hump where the bumper or belly catches the dirt: it shoves the clump over and keeps going",
            "Sit in a few machines and look down: hands on the sticks and the wheel, feet on the pedals",
            "Multiplayer: press T, type something, Enter: your friend sees it with your name",
            "In the dozer press T: the blade tilts, Enter opens chat instead",
            "Look closely at a wheel loader's and a dump truck's wheels and cab: nothing see-through",
            "Stack a block on another, put the hook low by the bottom one's loop and press the chain key: it hooks the top one",
            "Drop a block (land level off, away from a wall), drive into it with the dozer: it shoves it. Snap one into a wall and bump it: it doesn't move",
            "Let a block go swinging next to a wall: it snaps in and the block below stays in line",
            "House site: the level marks on the pad don't cover the orange/green footing marks",
            "Esc > Settings > Game: turn the label opacity down: the house site label fades; walk away: it gets smaller",
            "Esc > Settings > Controls: bind the chain key to a D-pad direction on the controller and use it in the excavator",
            "Dozer: drive over loose dirt with the blade up: dirt in front of the blade stays near 0",
            "Tick something off this list: it disappears, and stays gone after you quit and load",
            "Build a few blocks in a wall, save, quit and load: every block is exactly where it was, still straight",
            "Leave the excavator with its arm all the way up, save, quit and load: the arm is still up",
            "Load blocks onto the semi's lowboy: the bottom-left panel shows the tonnes on and the tonnes free",
            "House site: where the pad is too high, orange squares show on it; footings still to dig show orange, not blue",
            "Set a block down, then bump it with the bucket and the dozer blade: it doesn't move or tilt",
            "Snap a block onto the end of a wall where the dirt dips a little: dirt fills in under it and it sits level with the wall",
            "Build a short block wall on the dirt and push dirt up against it: it stays behind the wall, none leaks out at the bottom",
            "Excavator on a slope: go into the cab (V), turn the house round: you still look out of the windscreen, not at the roof or floor",
            "Dirt field, lumpy ground: hook a block, land level on, let it go over the lumps: it sits flat and square and doesn't rock or roll",
            "Carry on a wall along bumpy dirt: each block snaps in level with the last and stays put",
            "Excavator chain: hook a block and swing it out away from any wall: a blue outline shows on the ground under it; let go: it sits there flat and square",
            "With a block on the chain, press /: land level turns off (the panel says so); let go: it drops as it hangs. Press / again to turn it back on",
            "In the excavator, the bottom-left panel lists the chain keys (H, Y/U, and with a block on: , . and /), nothing cut off",
            "Excavator chain: set one block down, lift another and hold it over the first: a green block shows on top; let go: it lands on top, lined up",
            "Hold a block on the chain off the end or the side of a block: the green block shows end to end or side by side; let go: it goes there, face to face",
            "Phone (P): Messages, Jobs, Build a house and Clean up tabs all show along the top, on every page",
            "Mixer truck (or any machine) parked in the dirt field against a bank or in a dug hole: look at it: Reposition and Call a tow truck are there to use",
            "Backfill dirt all round a machine, then dig one side clear down to its wheels: it's free (Reposition works, it drives out)",
            "Block yard: drive a semi with its lowboy off the end of West Ave along the yard's south lane: it fits, stops in the painted bay, and drives on out past the concrete plant",
            "Block yard: with a trailer in the bay, press Buy on lock blocks five or six times fast: they load in neat rows, none fly off",
            "Excavator chain: lift a block, set it down, then let the next go near its end: it squares up and butts on; one over the joint sits on top across it",
            "Excavator chain: while a block hangs, press , and .: it turns and stays turned; turn it 90° by a wall's end for a corner",
            "Phone, Clean up tab: drop a few blocks loose, collect them: they go, the wall stays, and you get half the price back",
            "Grader: drive the front wheels up onto a dirt pile or bank: the front tyres stay on the ground and climb it, the front end doesn't jump up ahead of them",
            "Grader: drive with one side's wheels over a bump: the front axle and the rear tandem on that side rock over it and the cab stays near level",
            "Grader: grade a rough strip as before: it still leaves a smooth road",
            "Multiplayer with a friend who downloaded the zip: with Steam open, the game finds Steam and you can join each other",
            "Play for 5 minutes: an \"Autosaved\" note shows; quit and reload: the world is as you left it",
            "Close the game window (or Quit) without saving: start it again and load the world: your last changes are there",
            "Pause, Main Menu: it saves before it leaves; the world is in the Single Player list",
            "50 t excavator, full bucket: tip it slowly out to the dump angle: the dirt slides over the grey lip and teeth and falls off the end, none falls through them",
            "Options, show FPS on: dig a trench with an excavator and push dirt with a dozer: the frame rate should hold steadier than before",
            "Look round the town: every house has its walls, roof, windows, door and steps; knock a fence or a shed with a machine: it still tips over",
            "The dirt field after digging: the cut shows topsoil, clay, sand and gravel colours as before; nothing see-through or missing on the ground",
            "Grass: close up it's as thick as ever; far off it's thinner but there's no hard edge where it changes",
            "Dealer, Trucks: buy the Dump Truck 5 t and Dump Truck 10 t (end of the list): load them, drive, tip the box: the tailgate swings open; hitch a trailer to the pintle hook",
            "Articulated Haul Truck 25t: steer: it bends at the hitch and the front wheels swing with the cab; load it with an excavator, tip it out",
            "Articulated Haul Truck 50 t (was the 60 t mining truck): an old save that had the mining truck gives you this one; load, haul and tip",
            "Wheel Loader 6 t, 15 t and 30 t: steer: the front frame bends with the arms and bucket; tip the bucket: the Z-bar linkage moves; dig a heap, carry it, load a truck",
            "Look at the new cabs from outside and inside: blue glass, seat and controls, nothing see-through that shouldn't be",
            "A cured foundation: phone, Build tab, your site: Have the house built: you pay, the walls rise, then the roof goes on (about a minute)",
            "The finished house: it has an address on the nearest street and a map marker; walk up to it: it says it's yours; press E: the phone opens on it",
            "Sell it from the phone: the money's well over what you spent; the buyer's name shows on the house; save and load: it's still there, sold",
            "Multiplayer: a friend sees your site, the concrete in it and the house going up; sell it and it's sold for them too",
            "A dug site (ready for concrete): pour from the mixer over the footings: it fills the trenches first, the label counts the m3 up",
            "Move round the site and fill the slab: the label says which side still needs it; at 97% it says curing (3 minutes) and turns light grey",
            "Drive a machine onto the poured concrete: it holds you up; try digging it with a bucket: it won't dig",
            "Cured: the site says ready for the house; save and load: the concrete is still there",
            "Dealer, Trucks: buy the Concrete Mixer Truck (on the end of the list)",
            "Concrete plant (east of the block yard, on the map): back the hopper in under the chute, press R in the cab, order a load: you pay and the drum fills while it turns fast",
            "Drive a loaded mixer: drum turning slowly, it feels heavy; the cab shows the workable time counting down",
            "Arrow keys swing and tip the chute; hold E to pour: concrete runs down the chute into a puddle that spreads and goes hard",
            "Leave the concrete 20 minutes: it goes off and won't pour; wash the drum out from the truck's menu; save and load: the drum keeps its concrete",
            "Phone (P), Build a house tab: ten plans, each with a drawing of its footprint and footings, its size, depths and price",
            "Set out a plan: it follows where you look; Q/E or the wheel turns it, Page Up/Down moves the pad, it goes red with the reason over a street, a house or a steep slope, Enter or a click sets it down and charges you",
            "Dig the footings with an excavator: each stretch turns green once it is deep enough",
            "Level the pad with a dozer or loader: orange patches (too high) turn green as you cut them down; the label over the site and the Build tab count it up",
            "Pad and footings done: the site says ready for concrete; save and load: the site is still there",
            "Excavator chain: press H in the excavator: the chain runs out and the game keeps running",
            "Concrete block: set one down, then dump and push dirt round and onto it: it does not move",
            "Concrete block: drive a dozer or loader into a set-down block: it gets pushed",
            "Wheel loader: all four wheels are there",
            "Wheel loader: bucket flat on the ground, drive into a heap: it fills across its width, curl back to top it up, raise and carry it to a truck without spilling",
            "Wheel loader: arms right down on flat ground and drive: it scrapes up a load and stays on its wheels",
            "Trailer: set blocks on the deck (excavator chain or the block yard): they get chained down by themselves once they stop; undo one by hand and it stays loose",
            "Trailer: tow it empty and with the biggest block, take a sharp turn at speed: it grips, follows and settles straight with no wagging",
            "Concrete block: set the barrier block on loose dirt: it sinks in and the dirt squeezes up round it; pour dirt on a block: it slides off the sides",
            "Excavator chain: let it down: it runs out slowly, swings as you move the arm, lies on the ground; the yellow hook is easy to see",
            "Excavator chain down: the marker is a small ring round the hook that turns green when a block loop is in reach",
            "Excavator chain: hook a block and swing it into the bucket and arm: it hits them; Y and U make the chain longer and shorter, and it never gets so short the block hits the bucket",
            "Dig a deep straight-sided cut with an excavator: the walls show the layers as level bands along the wall, no jagged teeth",
            "Mouse: in the menus and in game (also after alt-tab), the cursor never leaves the game window for another monitor",
            "Main menu: watch the 20 t dig for a minute: no pointed mound of dirt grows in front of the bucket or at the end of the trench",
            "Excavator (20 t): dig a trench in fresh ground with the bucket open, pull the stick in: it fills without piling a mound in front, and a full bucket dragged on still moves and spills behind it",
            "Dozers: push a long heap with each dozer (small, 22 t, mining): the game stays smooth, the heap rolls and spills off the ends like before",
            "Mining dozer: keep pushing one huge heap for half a minute: no freezes, and the heap settles into a normal slope (no tall spikes)",
            "Main menu: watch the machines behind it for a minute: the excavator digs and loads the truck, the truck tips, the dozer pushes dirt",
            "Main menu: start a new game and walk over to where the menu machines were working: the ground is untouched",
            "Excavator: hold the boom down with the bucket flat on dug dirt: the machine lifts so you can turn, no lag, the dirt doesn't get shoved about",
            "Excavator (try the 90 t): dig a few buckets: no spikes of dirt left standing in front of the bucket",
            "Skid steer: dump a full bucket: it pours out along the whole edge, not one stream from the middle",
            "Multiplayer: host a game: when it has loaded, it asks you to invite friends, with friends in the game at the top",
            "Excavator: fill the bucket, keep it in the dirt and pull the stick in: it keeps moving and drags the dirt towards you instead of stopping dead",
            "Block yard (next to the landscape supply): back a trailer into the painted bay, buy some lock blocks: they're loaded onto the trailer",
            "Look at a block on the trailer, F: chain down the whole load, then drive off: they ride with the trailer and don't slide",
            "Excavator: press H to let the chain down, put the hook by a block's loop, H again: it hooks on; lift and swing it, set it down, H lets it go",
            "Stack blocks into a wall on a slope and pile dirt behind it with the excavator or dozer: the dirt stays behind the wall",
            "Save with blocks on a trailer and some on the ground, load it: they're all back, the chained ones still chained",
            "Multiplayer: buy blocks and unload them with the chain: your friend sees them load, ride, swing and land",
            "Dealer: buy the Mining Shovel 150 t and the Mining Haul Truck 60 t: dig and load the truck",
            "Look at the wheel loader and the dump trucks: detailed like the rest of the fleet",
            "Dozers (try the mining dozer): blade down, drive into fresh ground: it cuts smooth, no bouncing or porpoising",
            "Multiplayer: one of you dozing and one digging: check how smooth it is (tell me the fps if it still lags)",
            "Grader: drop the blade to just touch and drive over rough ground: one pass leaves a smooth, even dirt road with a windrow at the side",
            "Drive a truck over a graded road: it stays smooth, no deep ruts",
            "Dig a deep pit and doze a cut: the walls are clean faces with layers in bands, no saw teeth, no long streaks, no grass at the corners",
            "Excavator (try the 50 t): dig a big hole: no dirt shooting straight up out of the ground, no lag",
            "Sit in an excavator or dozer on a slope: you lean with the machine; a friend in one leans too",
            "Dozer: lower the blade right down and drive into fresh topsoil: it cuts as deep as the blade's set and keeps cutting, the front doesn't ride up out of it",
            "Mining dozer: push a big heap a long way with the blade down: it keeps cutting, it doesn't climb up onto the ground",
            "Skid steer: tip the bucket down and drive into the dirt: it cuts in and fills; lift it out still tipped down and it pours",
            "Multiplayer: watch your friend push a lot of dirt with a dozer: no lag, and you still see their clods roll",
            "Excavator: shove the bucket straight down with the boom as hard as it goes: it barely goes in, the machine lifts, no dirt sprays and the bucket stays empty",
            "Excavator: open the bucket out and drag it in with the stick: it only takes a little dirt; curl it in as you pull and it fills",
            "Excavator: fill the bucket and lift it out curled: nothing falls out. Lift it out opened: it pours",
            "Excavator: dig a hole: the dirt it can't hold rolls off ahead of the bucket, not on top of it",
            "Look at a pit and heap up close: the facets are about half the size they were, and far off the ground fills in as you get close (no gaps or seams)",
            "Push dirt with a dozer and dig with an excavator: the frame rate feels as smooth as before (or better)",
            "Excavator: dig slowly and watch the bucket: the dirt goes away exactly where the bucket passes, no bucket inside drawn dirt",
            "Excavator: curl and pull in: the clumps come into the bucket at the teeth and tumble in, they don't pop up at the back",
            "Excavator: curl the bucket out and push a pile with its back, or swing it sideways through a pile: the pile gets shoved, the bucket stays empty",
            "Excavator: force the boom down into hard ground: the arm stops and the machine lifts up on the bucket instead of the bucket going in",
            "5 t excavator and dozers: lower the blade into the dirt standing still: the front lifts like on pavement",
            "Dump a full bucket on the ground and into a truck: the clods land as big as they were in the bucket",
            "Loose dirt has only a few clods on it now, not a carpet of them",
            "Excavator: dig a pit and dump the dirt beside it: the pit and the heap show lots of small facets and rounded sides, not big flat triangles",
            "Excavator: dig a ditch along a line: the walls go straight down and stay standing",
            "Dig a deep hole in sand: the walls cave in after a moment; in topsoil a 1 m hole keeps its walls",
            "Drive and look around the mine and town: the frame rate feels smoother, far ground fills in with detail as you get close (no gaps)",
            "Load one of your old saves: everything you dug is still there, as deep as before",
            "Dozer: lower the blade a little and push: the dirt rolls ahead as clods, piles up and spills off the ends, smooth with no jumps",
            "Dozer: push a long way with the blade below the ground: the machine stays level instead of nosing down into the cut",
            "Grader: angle the blade and drive: the clods roll along it and off the trailing end into a row",
            "Multiplayer: watch your friend push dirt: you see their clods roll in front of their blade, and the ground matches after",
            "Town: walk along East Ave and the north edge of town: no deep pit, the yards are flat and meet the hills",
            "Trench job on a slope: the blue box follows the ground, dig it and get paid",
            "Load an old save: what you dug in town is still there, at the same depth",
            "Multiplayer: your friend tilts a trailer deck: it moves on your screen right away. Then tilt one hitched to their truck yourself",
            "Main menu > Options: change the volumes, graphics and a key binding before loading in, then check they stuck in the game",
            "Excavator: hold stick in + curl + swing together (try the number pad 8/5/4/6 for boom and bucket): the panel shows all of them moving",
            "The game starts as Down and Dirty, and your saved worlds are still there",
            "Main menu: an excavator loads dump trucks behind the menu while a dozer pushes dirt to it",
            "Music: lofi plays in the menu and in the game; Esc > Audio: music volume, Next song, music while playing",
            "Excavator: the hydraulics whine as the arm moves, groan when you dig hard, and the dirt scrapes and pours",
            "Dozer: the blade scrapes as it pushes dirt, the tracks clank as you drive",
            "The menus all match: pause menu, settings tabs, key bindings, map, phone, dealer",
            "Multiplayer: the host quits, your friend goes back to the main menu with a message",
            "Multiplayer: join a friend while you're in your own world: you get their world",
            "Multiplayer: dump a truck into a pile: your friend sees the same pile, and can dig it",
            "Multiplayer: drive near each other with a bad connection: friends' machines move smoothly",
            "Pause single player (Esc): the engine and world sounds stop, the music keeps playing",
            "Accept a trench job: drive into town by the directions in the text (welcome board, street signs, orange beacon) and find the house",
            "Dig a trench to the light blue box: as wide and as deep as it shows, and get paid",
            "Get a few trench jobs: they're in different places on the lot, and different lengths, depths and widths",
            "Bump a mailbox or fence on a job: it falls over, they text you, and the pay is less",
            "Drive around town: the houses are all different (sizes, roofs, colours, fences, sheds, trees)",
            "Hitch a trailer with a skid steer to a dump truck, tow it to a job with gravel in the box, unhitch, dump and spread",
            "Look at the landscape supply bin: the text sits in its box",
            "Fill a loader bucket: the BUCKET FULL bar shows the whole message",
            "Two monitors: open the map / phone / menu, the mouse stays on the game's screen",
            "Multiplayer: accept a job with Share with crew, have your friend finish it, you both get half",
            "Multiplayer: take a job Just me, your friend's phone shows it's yours",
            "Open the map (M): scroll to zoom, drag it around, find your machines by their icons",
            "Look around: your arrow on the map and minimap turns with you",
            "Check the compass at the top isn't crowded any more",
            "Get a text: the new-message notice shows above the minimap",
            "Multiplayer: haul an excavator on a lowboy, your friend sees it move smoothly with its tracks still",
            "Drive the new road from the heavy yard over the hill to the town",
            "Wait for a text, open your phone (P), accept a job",
            "Buy gravel at the landscape supply: back the truck under the bin",
            "Dump the gravel on the driveway, unload a skid steer at the curb and spread it, then Finish on the phone",
            "Save in town, load: your jobs, texts and the dug yards come back",
            "Multiplayer: a friend sees the gravel and ditches you make in town",
            "Equipment dealer: click the categories, hover over the machines for their pictures and specs, buy one",
            "Upgrade the wash plant, save, load: the upgrades are still there",
            "Dig a deep hole with the 90 t, as deep as the arm reaches",
            "Controller: excavator, hold RT and steer the tracks with the left stick",
            "Dump truck: tailgate FULL OPEN, raise the box: the load rushes out in a few seconds",
            "Read the Dev Blog on the main menu",
        };

        // A tick is kept by the item's own words, not its place in the list or the build: ticked off, an item is gone
        // for good, through new builds and new items. It only comes back if it's reworded (there's still a problem with it).
        static string Key(int i) => $"testdone.{Hash(TestList[i])}";
        static string OldKey(int i) => $"test.{TestListVersion}.{i}"; // (ticked before ticks were kept by the words)
        static uint Hash(string s) { uint h = 2166136261; foreach (char c in s) { h ^= c; h *= 16777619; } return h; }
        // (read from the settings store once: it's the Windows registry, and the list was checked every time the HUD
        // drew, several times a frame, which made the memory clean-up hitches)
        static bool[] doneCache;
        /// <summary>Goes up each time a test is ticked or put back (so a drawn list knows to measure itself again).</summary>
        public static int DoneVersion { get; private set; }
        public static bool Done(int i)
        {
            if (doneCache == null || doneCache.Length != TestList.Length)
            {
                doneCache = new bool[TestList.Length];
                for (int k = 0; k < doneCache.Length; k++) doneCache[k] = ReadDone(k);
            }
            return doneCache[i];
        }
        static bool ReadDone(int i)
        {
            if (PlayerPrefs.GetInt(Key(i), 0) == 1) return true;
            if (PlayerPrefs.GetInt(OldKey(i), 0) != 1) return false;
            PlayerPrefs.SetInt(Key(i), 1); PlayerPrefs.DeleteKey(OldKey(i)); PlayerPrefs.Save();
            return true;
        }
        public static void SetDone(int i, bool done)
        {
            PlayerPrefs.SetInt(Key(i), done ? 1 : 0); PlayerPrefs.DeleteKey(OldKey(i)); PlayerPrefs.Save();
            if (doneCache != null && i < doneCache.Length) doneCache[i] = done;
            DoneVersion++;
        }
        public static int DoneCount() { int n = 0; for (int i = 0; i < TestList.Length; i++) if (Done(i)) n++; return n; }
    }
}
