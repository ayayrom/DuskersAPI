# DuskersAPI feature checklist

Checked items are available in **DuskersAPI 1.2.2**. See the
[game coverage audit](game-coverage-audit.md) for fixes and measured limits. To try one,
follow the link under its heading. If you're just getting started,
[build a working mod](starters.md) or [browse the guides by task](README.md).

| Looking for | Go to |
| --- | --- |
| Plugin startup, events, content and saves | [API foundations](#api-foundations) |
| Commands, drones, rooms, enemies, hazards and F3 | [Roadmap areas](#roadmap-areas) |
| Missions, navigation, devices, combat and cargo | [Additional gameplay hooks](#additional-gameplay-hooks) |
| Maps, travel, boarding, custom ships and stories | [Campaign and scenarios](#campaign-and-scenarios) |
| Controls, screens, graphics and audio | [Interface and assets](#interface-and-assets) |
| Multiplayer, examples, diagnostics and tests | [Developer support](#developer-support) |

See [which build to install](compatibility.md#choose-the-right-build)
before using these features. The [original 0.2.1 report](../tests/Validation.md)
covers an earlier build. [Verification](verification.md) explains which
checks use an installed game.

## API foundations

### Compatibility and lifecycle

See [plugin lifecycle, events and diagnostics](plugin-lifecycle.md).

- [x] Game and API version checks
- [x] Feature detection
- [x] Mod initialization and shutdown
- [x] API readiness events
- [x] Scene and campaign events
- [x] Registration ownership and cleanup
- [x] Dependency and load order diagnostics
- [x] Harmony patch compatibility

### Objects and actions

[Choose a snapshot or a live object](plugin-lifecycle.md#when-to-use-game-objects).

- [x] Persistent IDs and lookups
- [x] Stale reference checks
- [x] Mission and campaign identifiers
- [x] Advanced Unity object access
- [x] Main-thread scheduling
- [x] Pending task cancellation
- [x] Action validation
- [x] Results and failure reasons

### Events

[Log a mission start](plugin-lifecycle.md#log-the-start-and-end-of-a-mission) or [cancel an action](plugin-lifecycle.md#intercept-actions).

- [x] Before and after hooks
- [x] Cancellable events
- [x] Handler priorities
- [x] Automatic event unsubscription
- [x] Per-mod error reporting
- [x] Event tracing

### Content registration

[Load definitions, C# behaviors and custom save data](content.md).

- [x] Namespaced IDs
- [x] Data files and schemas
- [x] C# behavior registration
- [x] Cross-mod content references
- [x] Duplicate ID detection
- [x] Validation errors with file locations
- [x] Override precedence
- [x] Missing content fallback
- [x] Per-mod random seeds

### Save safety

[Restore a campaign](modded-runs.md#restore-a-backup) or [store data for a mod](storage.md).

- [x] Keep campaign, daily and weekly saves in `Duskers-Modded`
- [x] Keep settings, aliases, boards and local statistics separate from vanilla files
- [x] Block access to the vanilla profile if modded folder creation fails
- [x] Log protection failures and request game exit
- [x] Per-mod storage
- [x] Profile, campaign and mission scopes
- [x] Save and load events
- [x] Save the loaded BepInEx plugin IDs and versions for each modded profile
- [x] Check for missing plugins and version changes before opening game files
- [x] [Back up, warn and continue](modded-runs.md#what-happens-when-mods-change) when a plugin is missing or its version changes
- [x] Recover custom items and upgrades from missing plugins
- [x] Custom content serialization
- [x] Schema migrations
- [x] Interrupted write recovery
- [x] Back up the full modded profile and [document manual restoration](modded-runs.md#restore-a-backup)
- [x] Restore backups in game

### Competitive safeguards

[Check which saves and Steam writes are affected](modded-runs.md).

- [x] Start a modded run whenever DuskersAPI loads, even as the only plugin
- [x] Automatic detection of mods that bypass the API
- [x] Block Steam leaderboard submissions during modded runs
- [x] Block Steam statistics and achievement changes through shutdown

## Roadmap areas

### Terminal commands

[Register a command and read drone targets](terminal-commands.md#register-the-command).

- [x] Native console adapter
- [x] Registration and disposal
- [x] Reattachment across missions
- [x] Command name conflict checks
- [x] Native argument parsing and argument count validation
- [x] Single and multi-drone targeting
- [x] Context-sensitive commands
- [x] Descriptions and help examples
- [x] Command name autocomplete
- [x] Replies and alerts
- [x] Handler error isolation

### Drone control

[Send a drone back to the ship](drone-control.md).

- [x] Selection controls and events
- [x] Movement, turning and braking
- [x] Room and coordinate navigation
- [x] Order queues with per-step results and interruption handling
- [x] Movement cancellation
- [x] Damage and repair
- [x] Disable and revive
- [x] Spawn, recover and remove
- [x] Rename, renumber and reorder
- [x] Health, speed and upgrade slots

### Rooms and power

[Read a room’s power state and find its source](rooms-and-doors.md).

- [x] Room geometry and coordinates
- [x] Corridors and adjacency
- [x] Occupants, items and devices
- [x] Room flags, clearing and change notifications
- [x] Room labels and boarding assignments
- [x] Discovery and exploration controls
- [x] Discovery and occupancy events
- [x] Scan state and visibility
- [x] Power inlets and connections
- [x] Generator controls
- [x] Power routing
- [x] Power change events
- [x] Immediate room transition events

### Doors and airlocks

[Open a door or change docks](rooms-and-doors.md#doors-and-airlocks).

- [x] Door and airlock lookup
- [x] Room connections
- [x] Position, power and health
- [x] Obstructions
- [x] Opening, closing and partial movement
- [x] Prying and welding
- [x] Disconnection and reconnection
- [x] Damage, repair and stuns
- [x] State change events
- [x] Door and seal failures
- [x] Airlock safety warnings

### Resource access and modification

[Cargo and fuel](cargo.md) covers ship storage, supplies and drone gathering.

- [x] Scrap
- [x] Propulsion fuel and reserves
- [x] Jump fuel
- [x] Rations
- [x] Inventory capacity
- [x] Cargo and drone inventories
- [x] Item transfers and disposal
- [x] Pickup and inventory events
- [x] Fuel extraction

### Upgrades and modifications

[Use the native workshop](cargo.md#use-the-native-workshop) or
[create a repair upgrade and a crafting recipe](equipment.md).

- [x] Custom drone upgrades
- [x] Custom ship upgrades
- [x] Permanent ship systems
- [x] Native repair and modification quotes, crafting, refills and cargo recycling
- [x] Custom upgrade modifications
- [x] Upgrade costs, weights and availability
- [x] Installation, removal and swapping
- [x] Activation and cancellation
- [x] Arming and disarming
- [x] Charges, cooldowns and duration
- [x] Activation, expiry and power events
- [x] Usage history
- [x] Usage and travel wear
- [x] Failure chances and breakage
- [x] Repair, recharge and resupply
- [x] Modification eligibility and stacking

### Enemies and AI

[Create a guard that starts patrolling after three seconds](enemies.md#register-a-variant).

- [x] Custom enemy types and attributes
- [x] Enemy locations and condition
- [x] Spawning, relocation and removal
- [x] Infestation density and placement
- [x] Enemy room changes
- [x] Custom AI states and transitions
- [x] Perception and target selection
- [x] Patrol and investigation
- [x] Pursuit, retreat and attacks
- [x] Door access and breaching
- [x] Lure, stealth and probe reactions

### Hazards and timed events

See [hazards](hazards.md) for the mission clock, pressure and radiation.

- [x] Custom environmental events
- [x] Timing, probability and cooldowns
- [x] Pressure loss and recovery
- [x] Vacuum suction and ejection
- [x] Radiation sources, spread and exposure
- [x] Radiation containment and venting
- [x] Decontamination
- [x] Asteroid impacts and debris
- [x] Hull breaches and room destruction
- [x] Vent activity and outbreaks
- [x] Hazard change events

### Ship generation

See [generation](generation.md) for native rules and seeds, and
[ship layouts and scenarios](boards.md) for board design, validation and boarding.

- [x] Custom generation rules
- [x] Ship classes and templates
- [x] Layout and salvage seeds
- [x] Ship and room dimensions
- [x] Room and corridor generation
- [x] Door and airlock placement
- [x] Vents and boarding locations
- [x] Power, fuel and subsystem placement
- [x] Terminal and defense placement
- [x] Drone, enemy and loot spawns
- [x] Infestation probabilities
- [x] Connectivity and difficulty checks
- [x] Handcrafted ship layouts

### F3 mod management

[Change settings or select a plugin list](modded-runs.md#use-the-f3-menu).

- [x] Show the isolated profile on the main menu and explain Steam restrictions in F3
- [x] Show a backup warning and identify the backup folder in F3
- [x] Searchable mod list
- [x] Authors, versions and descriptions
- [x] Dependency status and conflicts
- [x] Per-mod settings and validation
- [x] Restart warnings
- [x] Startup error details

## Additional gameplay hooks

### Mission control

[Mission control](mission-control.md) covers extraction, clock controls and summaries.

- [x] Scenes and starting conditions
- [x] Start, pause and resume
- [x] Timer and simulation speed controls
- [x] Abort and restart
- [x] Extraction requests and exit events
- [x] Stranded drones and abandoned equipment
- [x] Mission outcomes and failure reasons
- [x] Inventory changes since boarding
- [x] Salvage and mission summaries

### Fleet and recovery

See [fleet and travel](fleet-and-travel.md) for notes and flight history.

- [x] Engine and handling traits
- [x] Drone notes
- [x] Mission and travel history
- [x] Manual and autonomous control
- [x] Self-destruction
- [x] Abandoned drone salvage
- [x] Companion encounters and rescue
- [x] Damage, destruction and recovery events

### Navigation

[Plan a route and check for arrival](drone-control.md#events).

- [x] Position, heading and velocity
- [x] Waypoints and reachability
- [x] Pathfinding costs
- [x] Obstacle avoidance
- [x] Blocked routes and door delays
- [x] Arrival and collision events
- [x] Movement command queues
- [x] Towing and release
- [x] Loose ship upgrade targets

### Shipboard devices

See [ship systems and devices](ship-systems.md) for terminal links and device control.

- [x] Terminal capabilities and connections
- [x] Surveys and ship scans
- [x] Automated defenses
- [x] Device damage and repair
- [x] Device discovery and stun state
- [x] Transporter receivers and destinations
- [x] Scanner and sensor outages

### Drone abilities

See [drone abilities and deployables](drone-abilities.md).

- [x] Hidden salvage scans
- [x] Gathering, automatic fuel pumping and scrap collection
- [x] Drone-operated generators, terminals and pry commands
- [x] In-mission upgrade transfers and native slot and ability events
- [x] Motion and area sensors
- [x] Probes and connection status
- [x] Sensor readings
- [x] Field repairs
- [x] Speed boosts
- [x] Teleporting drones, sensors and traps
- [x] Turret targeting and ammunition
- [x] Lures
- [x] Mines and traps
- [x] Stun and sonic devices
- [x] Stealth and detection
- [x] Shields and radiation protection
- [x] Deployable placement and retrieval

### Ship abilities

See [ship systems and devices](ship-systems.md) for native upgrade actions and targeting.

- [x] Surveys and radiation detection
- [x] Remote power
- [x] Power Manager grids and individual connections
- [x] Single and group transport
- [x] Ship decontamination with charge consumption
- [x] Quarantine bypass
- [x] Long-range scanner settings
- [x] Cannon targeting
- [x] Electronics overload
- [x] Ejected item recovery
- [x] Soder door controls

### Enemy behaviors

[Choose orders for a brute, patrol bot, slime or swarm](enemies.md#orders).

- [x] Sightings and last known positions
- [x] Swarm coordination and vent spawning
- [x] Brute charges and impacts
- [x] Patrol bot scans and targeting
- [x] Slime growth, hibernation and replication
- [x] Boarding vessel infestations
- [x] Enemy persistence across visits

### Combat

[Damage and projectiles](combat.md) includes a custom launcher example.

- [x] Custom weapons and projectiles
- [x] Trajectories, collisions and impacts
- [x] Range, accuracy and cooldowns
- [x] Custom damage types
- [x] Direct and area damage
- [x] Radiation and impact damage
- [x] Damage interception
- [x] Resistances, immunities and stuns
- [x] Combat and death events
- [x] Enemy salvage drops

### Loot and crafting

[Deliver a bonus with scrap](enemies.md#loot) or [craft an item](equipment.md#materials-and-recipes).

- [x] Custom items and resources
- [x] Loot visibility and contents
- [x] Salvage placement and loot tables
- [x] Crafting and modification recipes
- [x] Crafting costs and yields
- [x] Repair and resupply prices
- [x] Dismantling returns
- [x] Crafting and maintenance events

### Trading

See [trading](trading.md).

- [x] Merchant stock
- [x] Prices and exchange rates
- [x] Buying, selling and bartering
- [x] Custom offers and restrictions
- [x] Transaction events

## Campaign and scenarios

### Campaign progression

See [campaigns, replays and difficulty](campaign.md).

- [x] Active mode and difficulty
- [x] Starting fleet, gear and resources
- [x] Survival time and records
- [x] Discovered upgrades and unlocks
- [x] Victory and defeat conditions
- [x] Player, galaxy and universe resets
- [x] Seeded replays
- [x] Difficulty progression

### Maps

See [maps, system generation and overlays](maps.md).

- [x] Universe, galaxy and system maps
- [x] Constellation and stargate links
- [x] Star system creation
- [x] Derelicts, stations, outposts and traders
- [x] Map generation seeds
- [x] Visit history
- [x] Map notes
- [x] Map icons and overlays
- [x] Short-range and long-range scans

### Travel

See [fleet and travel](fleet-and-travel.md) for destinations, costs, repairs and events.

- [x] Reachable destinations and distances
- [x] Fuel consumption and recharge
- [x] Travel time and costs
- [x] Ship and system travel
- [x] Stargate jumps
- [x] Departure, arrival and interruption events
- [x] Automatic drone repairs

### Boarding and docking

See [boarding and survey](boarding.md).

- [x] Ship name, class and age
- [x] Hull integrity
- [x] Quarantine and equipment requirements
- [x] Infestation and salvage estimates
- [x] Boarding roster and loadouts
- [x] Pre-boarding checks and warnings
- [x] Docking and undocking events
- [x] Airlock selection and redocking
- [x] Initial drone deployment
- [x] Derelict changes across visits

### Mothership and commandeering

See [commandeering](takeover.md).

- [x] Mothership condition and systems
- [x] Slot deterioration and failure
- [x] Takeover eligibility
- [x] Drone, cargo and upgrade transfers
- [x] Resource gains and losses
- [x] Takeover confirmation and cancellation
- [x] Ship ownership changes

### Board editor

See [ship layouts and scenarios](boards.md) for XML, brushes and campaign encounters.

- [x] Board import and export
- [x] Editor tools and brushes
- [x] Tiles, walls and corridors
- [x] Object placement and metadata
- [x] Layout validation
- [x] Scenario objectives and failure triggers
- [x] Campaign encounter selection

### Story and logs

See [stories and transmissions](stories.md) for branches, rewards and recovery.

- [x] Custom storylines and branching objectives
- [x] Native investigation progress and change events
- [x] Objective progress
- [x] Story prerequisites and rewards
- [x] Scripted logs and transmissions
- [x] Generated logs and substitutions
- [x] Corruption and fragment discovery
- [x] Log queues and reading history
- [x] Ship names, directives and cargo
- [x] Gameplay-triggered story events

### Tutorials and difficulty

See [training and help](training.md) for lessons, hints and warning prompts.

- [x] Training missions and tutorial steps
- [x] Contextual hints
- [x] Warning prompts and suppression
- [x] Help manual entries
- [x] Custom difficulty presets
- [x] Hazard and failure rates
- [x] Salvage scarcity and obstacle density

### Challenges and records

See [challenges and records](challenges.md) for seeded runs, scoring and profile awards.

- [x] Daily and weekly challenge rules
- [x] Custom challenges and scoring
- [x] Challenge progress and completion
- [x] Separate modded leaderboards
- [x] Mission, campaign and lifetime statistics
- [x] Custom counters and achievements
- [x] Achievement unlock events

## Interface and assets

### Console extensions

See [terminal commands](terminal-commands.md) for registration, execution and interception.

- [x] Built-in command execution
- [x] Command interception
- [x] Sequences and confirmations
- [x] Alias registration and editing
- [x] Command history and usage counts
- [x] Console layout and scrolling
- [x] Text prediction

### Input and menus

See [input and menus](input-and-menus.md) for bindings, layers and UI extensions.

- [x] Keyboard and controller bindings
- [x] Input focus and shortcut conflicts
- [x] Boot screens and loading transitions
- [x] Main, pause and options menus
- [x] Windows, dialogs and notifications
- [x] Boarding, trading and inventory panels
- [x] Tooltips, hints and status messages
- [x] Scaling, colors and accessibility
- [x] Localization

### Schematic and drone views

See [schematic and drone views](views.md) for cameras, overlays and timed outages.

- [x] Camera switching and view events
- [x] Position, zoom and tracking
- [x] Schematic icons and routes
- [x] Drone and ship HUD panels
- [x] Room outlines and hazard overlays
- [x] Drone vision and stale imagery
- [x] Video loss, warnings and recovery
- [x] Distortion, noise and camera filters
- [x] Lighting and rendering quality

### Assets and sound

See [visual assets](assets.md) for asset lifetimes, models and appearance.
See [sound and microphones](sound.md) for custom clips, native cues and faults.

- [x] Models, sprites and textures
- [x] Materials, shaders and visual effects
- [x] Drone skins and interface themes
- [x] Asset cleanup across scenes
- [x] Sound effects, music and ambience
- [x] Volume and spatial audio
- [x] Microphone faults and interference
- [x] Alerts, calls and interface sounds

## Developer support

### Multiplayer

See [multiplayer](multiplayer.md) for session setup, authority decisions,
checkpoint transfer and the parts a network mod must provide.

- [x] Separate session profiles and compatibility declarations
- [x] Seeded generation, simulation control and per-drone steering
- [x] Campaign content transfer and mission entity bindings
- [x] Versioned mission checkpoints and mod state providers

### Mod integration

See [load profiles](modded-runs.md#choose-which-plugins-load) to manage named plugin selections from F3.

- [x] Shared services between mods
- [x] Mod load profiles
- [x] Content and subscription diagnostics
- [x] Crash and compatibility reports
- [x] Per-mod performance measurements

### Documentation and examples

Build the [starter projects](starters.md) or open their source directly.
[Locator](../examples/Locator/Locator.cs) adds a command,
[HazardWatch](../examples/HazardWatch/HazardWatch.cs) marks known radiation and
[HoldPosition](../examples/HoldPosition/HoldPosition.cs) stops a selected drone.

- [x] Starter projects
- [x] [API reference](api-reference.md) and [compatibility guide](compatibility.md)
- [x] Gameplay examples
- [x] [Command examples](terminal-commands.md)

The `whereis` example belongs to a mod. DuskersAPI adds no gameplay commands.
See [packaging](packaging.md) for Windows, Linux, macOS and Proton release archives and local Thunderstore packages.

### Verification

Run the [portable campaign](verification.md#portable-campaign)
or the [installed game suite](verification.md#installed-game). Live testing so far covers Windows.
See [memory checks](verification.md#memory-checks) for allocation budgets and measured results.

- [x] Public API compatibility tests
- [x] Automate isolated game integration tests
- [x] Verify automatic isolation with DuskersAPI as the only plugin
- [x] Verify that a blocked modded folder leaves the vanilla save unchanged
- [x] Test plugin removal, version changes, malformed lists and failed backups
- [x] Test restoring full campaigns with custom content
- [x] Steam leaderboard isolation tests with simulated writes
- [x] Multi-mod command name conflict tests
- [x] Multi-mod conflict tests for other systems
- [x] In-game allocation checks
- [x] Automated gameplay checks across platforms
