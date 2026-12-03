namespace Mod3DynamicPlanet.Text
{
	/// <summary>
	/// Mod 3's player-facing strings, in a namespace of their own so vanilla's key walk (one key per field,
	/// <c>Mod3DynamicPlanet.Text.MOD3.NOTICES.&lt;ROW&gt;.&lt;FIELD&gt;</c>) and a translator's.po see only these
	/// (<see cref="OniFramework.Localisation"/>). Registered from <see cref="MarsNotices.Install"/>.
	/// The notice texts are -REPORT section 2: a short plain title, and a tooltip that states a fact and
	/// then a next step. A field in braces is filled from the state the row was raised on.
	/// </summary>
	public static class MOD3
	{
		public static class NOTICES
		{
			/// <summary>W-PWR-1: the lander's two batteries, combined, under 35 %.</summary>
			public static class W_PWR_1
			{
				public static LocString NAME = "Lander battery low";

				public static LocString TOOLTIP = "The lander's batteries are at {pct}. At 25 % the life-support chip starts switching things off to keep the airlock working. Charge them: put a Duplicant on the Manual Generator.";
			}

			/// <summary>W-PWR-2: the chip's stage 1 shed is in force.</summary>
			public static class W_PWR_2
			{
				public static LocString NAME = "Life support rationing power";

				public static LocString TOOLTIP = "Below its 25 % reserve the lander has turned off the cabin lights and stopped refilling the Atmo Suits. Suits will not top up until the batteries recover.";
			}

			/// <summary>W-PWR-3: the chip's stage 2 shed is in force.</summary>
			public static class W_PWR_3
			{
				public static LocString NAME = "Helium filter offline";

				public static LocString TOOLTIP = "The batteries are nearly flat and the lander has stopped filtering helium out of the cabin air. Helium leaking up from the fuel decks will now build up.";
			}

			/// <summary>W-HULL-1: the cabin's mean gas pressure under 80 kPa and its gas falling faster than the crew
			/// breathes it (Mod3 0.5.83).</summary>
			public static class W_HULL_1
			{
				public static LocString NAME = "Cabin pressure low";

				public static LocString TOOLTIP = "The cabin is at {kPa} and loses {leak} more than the crew breathes. Somewhere, air is leaving. Check the airlock and any hull you have cut a weld on.";
			}

			/// <summary>W-HULL-3: more than 10 kg of cabin air out through the door this cycle.</summary>
			public static class W_HULL_3
			{
				public static LocString NAME = "Airlock losing air";

				public static LocString TOOLTIP = "Every trip outside traded {kg} of cabin air for Martian air this cycle. The airlock pumps the chamber down first only when the console has the power to.";
			}

			/// <summary>W-HULL-4: helium over 5 % of the cabin's gas.</summary>
			public static class W_HULL_4
			{
				public static LocString NAME = "Helium in the cabin";

				public static LocString TOOLTIP = "Helium from the fuel decks is in the cabin air ({pct}). It is not poisonous. It just isn't oxygen. The helium filter in the nose removes it while it has power.";
			}

			/// <summary>W-PWR-4: night, the batteries under 60 % and discharging.</summary>
			public static class W_PWR_4
			{
				public static LocString NAME = "Night on battery";

				public static LocString TOOLTIP = "Sunrise is in {sunrise}. At the present draw the batteries last {lasts}.";
			}

			/// <summary>W-ATM-1: CO2 at the chip's sensor over 2 % for 60 s.</summary>
			public static class W_ATM_1
			{
				public static LocString NAME = "Cabin CO2 rising";

				public static LocString TOOLTIP = "The scrubber switches on at 1 % carbon dioxide and the cabin is at {pct}. Either it has no power, or it cannot keep up with this many Duplicants.";
			}

			/// <summary>W-ATM-2: the oxygen stock under 3 cycles of the crew's breathing (Bad under 1). The spec's title
			/// "Oxygen for {n} cycles" is fixed when the notification is made, so the count lives in the tooltip.</summary>
			public static class W_ATM_2
			{
				public static LocString NAME = "Oxygen running short";

				public static LocString TOOLTIP = "At {n} Duplicants breathing, the lander's oxygen lasts {cycles} cycles. Mars has none of its own. The CO2 Splitter makes it from the sky.";
			}

			/// <summary>W-ATM-3: chlorine over a trace in the cabin or a crewed room.</summary>
			public static class W_ATM_3
			{
				public static LocString NAME = "Chlorine leak";

				public static LocString TOOLTIP = "Chlorine has escaped the cooling loop into {room}. It is the loop's working fluid, and it does not belong in lungs.";
			}

			/// <summary>W-ATM-4: methane over 1 % in a room with oxygen over 10 %.</summary>
			public static class W_ATM_4
			{
				public static LocString NAME = "Methane in the air";

				public static LocString TOOLTIP = "The methane loop is leaking into {room}, and the room has oxygen in it. Those two should only meet inside an engine.";
			}

			/// <summary>W-WAT-1: drinkable water under 3 cycles of the crew's hydration (Bad under 1).</summary>
			public static class W_WAT_1
			{
				public static LocString NAME = "Drinking water running short";

				public static LocString TOOLTIP = "The colony has {cycles} cycles of drinking water. Mars keeps its water frozen: there is ice under the frost at the edge of the landing plain.";
			}

			/// <summary>W-WAT-2: no revealed Ice or Snow cell yet, at cycle 3.</summary>
			public static class W_WAT_2
			{
				public static LocString NAME = "No ice found";

				public static LocString TOOLTIP = "No one has found water ice yet. It lies in the frozen ground a short way out from the lander (rings 2-3).";
			}

			/// <summary>W-CRYO-1: a revealed Cryo Tank still holds its sleeper.</summary>
			public static class W_CRYO_1
			{
				public static LocString NAME = "Cryo Tank found";

				public static LocString TOOLTIP = "There is someone in there. Opening the tank wakes a Duplicant who has been asleep a long time, into whatever air is around the tank.";
			}

			/// <summary>W-CRYO-2: a Cryo Tank ordered open in air that cannot be breathed.</summary>
			public static class W_CRYO_2
			{
				public static LocString NAME = "Waking into vacuum";

				public static LocString TOOLTIP = "The Cryo Tank you have ordered opened is in Martian air. Its occupant will wake without a suit and suffocate. Wall it in and fill it with oxygen first, or cancel the order.";
			}

			/// <summary>W-FOOD-1: under 5 cycles of food and nothing growing.</summary>
			public static class W_FOOD_1
			{
				public static LocString NAME = "Rations running down";

				public static LocString TOOLTIP = "The field rations last {cycles} more cycles and nothing is growing. Mealwood needs dirt and breathable air to grow in, which the Martian sky is not.";
			}

			/// <summary>W-TEMP-1: the cabin or a crewed room under 0 C.</summary>
			public static class W_TEMP_1
			{
				public static LocString NAME = "Cabin getting cold";

				public static LocString TOOLTIP = "The air in {room} is down to {temp}. Under -10 C it starts to damage the crew's lungs. Insulate the walls, keep the hatch shut, and run a Space Heater on a Thermo Sensor.";
			}

			/// <summary>W-TEMP-2: the cabin or a crewed room under -10 C, the lung line, with the time left.</summary>
			public static class W_TEMP_2
			{
				public static LocString NAME = "Freezing air";

				public static LocString TOOLTIP = "The air in {room} is {temp}, cold enough to damage lungs. An unprotected Duplicant there lasts about {time}. Get the crew somewhere warmer, or heat the room now.";
			}

			/// <summary>W-FOOD-2: under 2 cycles of food, whatever is planted.</summary>
			public static class W_FOOD_2
			{
				public static LocString NAME = "Food running out";

				public static LocString TOOLTIP = "The colony eats its last ration in {cycles} cycles. Earth sells Sleet Wheat seed for liquid CO2 (Mod 4).";
			}

			/// <summary>The tutorial set ( section 3, <see cref="MarsTutorials"/>): a title in the message list, and a body
			/// that opens only on the player's click. Vanilla's Basic Controls and
			/// Priorities remain beside the Mars set, so no duplicate tutorial is needed.</summary>
			public static LocString TUTORIAL_TOOLTIP = "A note on keeping the crew alive on Mars. Click to read it.";

			public static class T_02
			{
				public static LocString NAME = "The crew";

				public static LocString BODY = "These three are the colony. There is no printing pod on Mars and nobody new will be printed. Two Cryo Tanks were buried near the landing site long before you arrived, and Earth will sell you a bionic Duplicant, at a price. Everyone else, you keep alive.";
			}

			public static class T_03
			{
				public static LocString NAME = "Going outside";

				public static LocString BODY = "Every Atmo Suit came down full. Outside the airlock there is nothing to breathe anywhere on this planet. The airlock console swaps the chamber's air with Mars' each time someone passes the outer hatch, so each trip outside costs some cabin air. The docks refill the suits from the nose deck, but only while the lander has power to spare.";
			}

			public static class T_04
			{
				public static LocString NAME = "Dig out the lander";

				public static LocString BODY = "The lander's pad came down buried. Digging it out is the first step on the long road home. Dig in suits, in daylight if you can: the night here is cold enough to freeze a Duplicant who stays out too long. Mark the dig, then give it a high priority.";
			}

			public static class T_05
			{
				public static LocString NAME = "Water from ice";

				public static LocString BODY = "Mars has water, it is just frozen. Ice lies in the frozen ground a short way out from the lander. Dig it, carry it inside, and let the cabin's warmth melt it. Every kilogram of it also matters later: it is where the colony's hydrogen will come from.";
			}

			public static class T_06
			{
				public static LocString NAME = "Air from the sky";

				public static LocString BODY = "The lander's oxygen is a stock, not a supply. The Martian sky is carbon dioxide, and a CO2 Splitter takes the oxygen out of it. The crew landed with Improved Oxygen researched, so build two now (one makes less oxygen than three Duplicants breathe), and feed them from an Active Vent on the hab roof, set to Inward and piped down to them. Until then, the oxygen canisters on the cabin floor are your margin: select one and Empty it into the room. That needs no power. The Canister Drainer in the nose starts switched off: turn it on and the crew carry every canister to it, and the oxygen goes to the suit docks instead of the room. The docks land full, and the drainer is the only thing that refills them.";
			}

			public static class T_07
			{
				public static LocString NAME = "The lander's library";

				public static LocString BODY = "The Research Station studies with dirt, and the dirt came with the ship. The crew landed with Improved Oxygen, which unlocks the CO2 Splitter, already studied; the dirt on board pays for what comes next. Durable Life Support, which unlocks the lander's own parts, needs research the lander cannot do.";
			}

			public static class T_08
			{
				public static LocString NAME = "A Martian day";

				public static LocString BODY = "The sun here follows Mars, not your schedule. It is up for about half the cycle, and the hours change with the seasons. The schedule's night is still the colony's own clock. Let the crew work outside while it is light, and keep them in when it is dark: the solar panels stop and the cold comes in.";
			}

			public static class T_09
			{
				public static LocString NAME = "The cold";

				public static LocString BODY = "Midnight on Mars is 220 K. Water lines outside freeze, and a frozen line bursts. Bury them, insulate them, or keep them moving. The cabin loses heat through its hull all night, and the morning gives it back.";
			}

			public static class T_10
			{
				public static LocString NAME = "Power";

				public static LocString BODY = "The lander runs on two batteries. Its life-support chip holds a quarter of their charge for the airlock, and below that it switches things off in order: lights and suit refills first, the helium filter last. The Manual Generator charges them by hand, and the RTG whenever it is in its dock.";
			}

			public static class T_11
			{
				public static LocString NAME = "Growing food";

				public static LocString BODY = "The rations will not last, and they do not spoil. Mealwood came with the ship. It needs dirt, a planter and air the Martian sky does not have. Earth sells Sleet Wheat seed for liquid carbon dioxide once you can fly a trade.";
			}

			public static class T_12
			{
				public static LocString NAME = "A small cabin";

				public static LocString BODY = "Three people in a cabin far from home get on each other's nerves. The painting and the flower pots came down with the ship for a reason. Decor, good food and enough sleep keep morale up.";
			}

			public static class T_13
			{
				public static LocString NAME = "Clean hands";

				public static LocString BODY = "Germs spread in a sealed cabin. The Hand Sanitizer runs on ethanol, and Mars has none. Earth sells it for liquid carbon dioxide.";
			}

			public static class T_14
			{
				public static LocString NAME = "Cold from the night";

				public static LocString BODY = "Mars' cold is a resource. Compress the sky at night and it condenses into liquid carbon dioxide, which Earth will trade for. Chain cooling loops (chlorine, then methane) and you can go cold enough to liquefy oxygen. Keep those loops sealed: their working fluids do not belong in a room.";
			}

			public static class T_15
			{
				public static LocString NAME = "The open sky";

				public static LocString BODY = "Mars has no magnetic field and a thin atmosphere, so its sky's radiation reaches the ground. Short walks are fine. Long ones add up.";
			}

			public static class T_16
			{
				public static LocString NAME = "Trade with Earth";

				public static LocString BODY = "Earth runs a Supply Depot three rings out. Fill a rocket with liquid carbon dioxide, select it on the starmap, and pick a trade in its panel: water, Sleet Wheat seed, ethanol, eggs, or a bionic Duplicant. A trade is locked once the rocket is on its way.";
			}

			public static class T_17
			{
				public static LocString NAME = "A crew member from Earth";

				public static LocString BODY = "This one came by rocket, not by Cryo Tank. A bionic Duplicant runs on Power Banks, not food. It breathes from its own oxygen tank, and when the tank runs low it refills it from oxygen canisters, or from the air around it.";
			}

			public static class T_18
			{
				public static LocString NAME = "Going home";

				public static LocString BODY = "The way off Mars runs through every system you have built: dig out the pad, raise the gantry, repair the engine in steel you refined, make liquid hydrogen and liquid oxygen here, load the supplies, and launch. The lander is ready to go home when you are.";
			}

			public static class T_20
			{
				public static LocString NAME = "A place of your own";

				public static LocString BODY = "The lander keeps three alive, but there is no room in it to grow. The first thing to build outside is a hab: a sealed room with an airlock, so the air stays in when a Duplicant walks through. The outline beside the lander shows where it goes. The Titanium Alloy in the cabin builds all of it, and a Duplicant carries four times as much of it as of rock. A Tile or door placed over rock digs its own cell when it is built, so there is no digging first.";
			}

			public static class T_21
			{
				public static LocString NAME = "Walls, floor and roof";

				public static LocString BODY = "Build a Tile on every pale square of the outline: the floor, the far wall and the roof of a room eighteen cells wide and four high: room for three Cots, both research stations and a kitchen, with space between them. Open the Base menu, choose Tile, pick Titanium Alloy and drag along the squares. A square goes away as soon as a Tile is ordered on it. If a cell inside the room is marked with a pick, dig it out with the Dig tool; nothing gets built there. Leave the two cells nearest the lander open: the airlock's first door goes there.";
			}

			public static class T_22
			{
				public static LocString NAME = "The inner door";

				public static LocString BODY = "The room has its walls. Now order a Pressure Door on the door outline in the gap you left: Base menu, Pressure Door, Titanium Alloy. This is the inner door of the airlock, the one on the hab's side. Leave it on Auto so the crew open it by walking through.";
			}

			public static class T_23
			{
				public static LocString NAME = "The chamber";

				public static LocString BODY = "Between the two doors of an airlock is a chamber two cells tall. Build the Tiles on the four squares above and below it, so only the doors open to the outside. Only one door is ever open, so the hab's air never meets Mars.";
			}

			public static class T_24
			{
				public static LocString NAME = "The outer door";

				public static LocString BODY = "Last part of the lock: order the second Pressure Door on the outline facing the lander, also on Auto. A Duplicant walking in opens the outer door, steps into the chamber, and it has shut by the time the inner one opens. Each pass loses the chamber's air to Mars, and that is the price of a lock with no pump.";
			}

			public static class T_25
			{
				public static LocString NAME = "Check the seal";

				public static LocString BODY = "Everything is built. The hab is checked for leaks now: any cell the room's air could escape through is marked in red. Close the gap with a Tile, or dig out whatever is jammed in a door, and the check passes on its own.";
			}

			public static class T_26
			{
				public static LocString NAME = "Bring the air";

				public static LocString BODY = "The hab is sealed, but it holds only thin Mars air. There are oxygen canisters loose on the floor of the lander's nose; clicking this message shows one. Select it, choose Move To and pick the marked cell inside the hab. When it lies there, select it again and choose Empty. One canister fills this room; a second gives the crew time to breathe it.";
			}

			public static class T_27
			{
				public static LocString NAME = "The hab holds air";

				public static LocString BODY = "Everywhere a Duplicant can stand in the hab, the air is breathable with both doors shut, and it is staying there. Beds, a table and farms can go inside now, and the crew can take their suits off once the Atmo Suit Docks stand by the inner door. Nothing in the hab makes oxygen or cleans its air yet, so the crew use it up: bring more canisters, and watch the carbon dioxide pool on the floor. Next the hab gets its own power, and then the airlock its pump, so the lock stops costing air.";
			}

			public static class T_28
			{
				public static LocString NAME = "Power for the hab";

				public static LocString BODY = "The Pressure Doors open slowly with no power, and the airlock's pump will need power too. Build the two Solar Panels and the Battery on their outlines on the hab's roof, and Wire on every yellow square: along the roof, down the inner wall and across the chamber floor to both doors. The lander carries the Glass for the panels and the Copper for the Battery and the Wire. A square goes away as soon as something is ordered on it.";
			}

			public static class T_29
			{
				public static LocString NAME = "The hab has power";

				public static LocString BODY = "Both doors are on one circuit with the panels and the Battery, so they open at full speed now. The panels charge the Battery while the sun is up, and the Battery runs the doors through the night. Rock over the roof shades the panels, so keep the sky above them open.";
			}

			public static class T_30
			{
				public static LocString NAME = "Move into the hab";

				public static LocString BODY = "The hab has air and power, so the crew can live in it. Build the three Cots, the Checkpoint and three Suit Docks just inside the inner door, the Gas Pump high in the room with the Gas Pipe down to the docks, and the second Battery on the roof, on their outlines. The pump fills the docks from the room's own air. Then give each Duplicant one of the new Cots, so they sleep in the hab and not in the lander.";
			}

			public static class T_31
			{
				public static LocString NAME = "The crew lives in the hab";

				public static LocString BODY = "Every Duplicant has a Cot in the hab, and the hab's docks keep their suits full. They take a suit at the Checkpoint on the way out and leave it there on the way in. The lander is a store and a workshop now, not the crew's home.";
			}

			/// <summary>The {room} names: the lander's cabin, and an enclosed space that is not a vanilla room type.</summary>
			public static LocString CABIN = "the cabin";

			public static LocString ROOM = "a closed room";
		}
	}
}
