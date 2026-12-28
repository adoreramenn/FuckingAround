# fucking around

adds a checkbox to the map screen that says **"Fucking around?"**. check it, and you don't lose your loot in that raid. for SPT 5.0.

**DISCLAIMER: vibecoded slop.** try it with cheap gear first. if you lose your favorite gun, that's the finding out part.

## why?
sometimes you just wanna run at a boss with your good shit and see if you can come out alive

## what you keep if you die
| | |
|---|---|
| your gear | yes |
| stuff you picked up | yes, but it's not fir anymore |
| hotkeys | yes |
| stuff you dropped | no. insurance still covers it though |
| quest items | no, the game resets those quests when you die |
| your dignity | no |

XP, health, stats and the ammo you wasted all still count.

## good to know
- it unchecks itself after every raid, so you can't forget that it's on.
- the game tells you when the raid starts if your loot is safe. **if it says it isn't working, believe it.**
- PMC only. dead scavs are just dead.
- works with Boss Force, the box goes on the same line as Force Black Division.

## install
extract into your SPT 5.0 folder, then restart the server and the game. it has a server half and a client half, and you need both.

## building it yourself
you need the .NET 10 SDK, and an SPT install that's been launched at least once. run this in both `Client` and `Server`:

`dotnet build -c Release -p:SPTPath=<your SPT folder>`

## license
[GPL-3.0](LICENSE), copyright (C) 2026 adoreramenn.
