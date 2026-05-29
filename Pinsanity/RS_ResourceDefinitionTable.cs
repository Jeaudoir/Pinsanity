// ============================================================================
// RS_ResourceDefinitionTable.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   The complete list of all resources tracked by the mod.
//
//   This is the ONLY file you need to edit to add or modify a resource.
//   This is also the only file anyone will ever actually read. Hello!
//
// HOW TO ADD A NEW RESOURCE:
//   Simply add one TrackResource() line to GetDefinitions() below.
//   You can either copy/paste an existing line, or use the template located below the table.
//   Config, scanning, and pinning all update automatically.
//
// TRACKRESOURCE PARAMETERS:
//   id                  - Unique name for each resource used in tracking and config.
//   friendlyName        - Display name shown with resource minimap pin labels.
//   parentName          - GameObject name to match. Supports:
//                         Exact:    "Pickable_Mushroom"   (allows (Clone) suffix)
//                         Wildcard: "Pickable_Barley*"    (any suffix)
//                         Multi:    "Birch1|Birch2"        (pipe-separated OR)
//   childName           - Name of child object to confirm match (or null).
//   grandchildName      - Name of grandchild object to confirm match (or null).
//                         Requires childName to also be set.
//   greatGrandchildName - Name of great-grandchild to confirm match (or null).
//                         Requires grandchildName to also be set.
//                         Used for deep fragment deposits (MT.GGChild).
//   category            - Category for bulk enable/disable in config.
//   checkMPicked        - When true, only pins the object when m_picked = false.
//                         Use for anything that respawns or has an availability state.
//   filter              - Additional condition beyond name/child match (or null).
//                         See Filter class below for available filter types.
//   materialTarget      - Controls fragment deposit scanning behavior (or null).
//                         MT.Child    = one pin per active child fragment
//                         MT.GCFrags  = one pin per active grandchild fragment
//                         MT.GGChild  = one pin per active great-grandchild fragment
//   iconStrategy        - How to find the icon sprite. See Icon enum below.
//   iconHint            - Prefab name for ObjectDB/ZNetScene lookup, or "IconN"
//                         for a specific pin type (e.g. "Icon6" = monster icon).
//                         Null for component-based icon lookup (Pickable, etc.)
//   enabledByDefault    - Whether this resource is enabled on first run.
//   note                - Optional advisory text shown below each resource.
//
// PIN TYPE LEGEND:
//   Icon0  = Fire (white)
//   Icon1  = House (white)
//   Icon2  = Hammer (white)
//   Icon3  = Dot (white)                <- default
//   Icon4  = Death/skull (white)
//   Icon5  = Bed (white)
//   Icon6  = Monster (white)            <- used for dungeons and spawners
//   Icon7  = Shout circles (yellow/red)
//   Icon8  = Shout (same as 7)
//   Icon9  = Boss (white)
//   Icon10 = Player (red pawn)
//   Icon11 = Exclamation (red)
//   Icon12 = Ping circles (blue)
//   Icon13 = Large dot (red)
//   Icon14+= Same as Icon13
//
// ICON STRATEGY:
//   Icon.Pickable        - Read from Pickable component on matched object
//   Icon.PickableItem    - Read from PickableItem component on matched object
//   Icon.DropOnDestroyed - Read from DropOnDestroyed component on matched object
//   Icon.ObjectDB        - Look up prefab by iconHint in ObjectDB/ZNetScene
//   Icon.PinType         - Use iconHint as pin type ("Icon3", "Icon6", etc.)
//                          No custom sprite; uses Valheim's built-in pin icon.
//
// FILTER TYPES:
//   null                         - No additional filtering
//   Filter.NameExcludes("x")     - Skip if object name contains "x"
//   Filter.MH("x")               - Material hint for fragment deposit type identification
//   Filter.HoneyCount            - Only pin when beehive honey count > 0
//   Filter.CC()                  - Chest: show empty/full state
//   Filter.CC("$item_x")         - Chest: only update pin when item x is present
//
// NOTE: 
//   Fragment-based deposits are tracked in two stages: see the header of
//   RS_FragmentProcessor.cs for a detailed explanation of how the scanning model works.
//
// ============================================================================

using System.Collections.Generic;

namespace Pinsanity
{
    
    // ============================================================================
    // CATEGORY NAMES
    // ============================================================================

    public static class Cat
    {
        public const string GeneralRes  = "GeneralResources";
        public const string Edibles     = "Edibles";
        public const string Farmables   = "Farmables";
        public const string Trees       = "Trees";
        public const string Minables    = "Minables";
        public const string Fragments   = "Fragments";
        public const string Materials   = "Materials";
        public const string Valuables   = "Valuables";
        public const string Dungeons    = "Dungeons";
        public const string Vegvisirs   = "Vegvisirs";
        public const string Allies      = "Allies";
        public const string Respawners  = "Respawners";
        public const string ModSettings = "ModSettings";
    }
    
    // ============================================================================
    // CATEGORY DEFINITIONS
    // Maps internal category IDs to their full friendly display names.
    // Used by the GUI to display category names in the settings panel.
    // Category IDs must match the Cat.* values used in RS_ResourceDefinitionTable.
    //
    // ORDER MATTERS: the order of entries in this array controls display order
    // in both the GUI nav column and the config file's [Resources and Labels] section.
    // To reorder categories in the GUI or config, reorder entries here.
    // ============================================================================

    public static class CategoryDefinitions
    {
        public static readonly (string Id, string DisplayName, string Note)[] Categories =
        {
            ( Cat.GeneralRes,  "General Resources",  null ),
            ( Cat.Edibles,     "Edibles",            "Pickable foods not plantable by players. Most respawn, some do not." ),
            ( Cat.Farmables,   "Farmables",          "Seeds found in nature, and planted by players" ),
            ( Cat.Trees,       "Trees",              "Excludes 'small' variants for noise reduction" ),
            ( Cat.Minables,    "Minables",           "Raw deposits and ores collected by pickaxe" ),
            ( Cat.Fragments,   "Minable Fragments",  "Once stricken, many deposits break into nodes (fragments). Hundreds of map pins can produce noticeable lag during scans; recommended only when actively mining, best disabled during normal exploration." ),
            ( Cat.Materials,   "Materials",          "'Things that help you make other things' ... I had a hard time categorizing these :P" ),
            ( Cat.Valuables,   "Valuables + Misc",   "Things of definite value, and of questionable value" ),
            ( Cat.Dungeons,    "Dungeon Entrances",  null ),
            ( Cat.Vegvisirs,   "Boss + Vegvisirs",   "Things that help you find and summon bosses" ),
            ( Cat.Allies,      "Allies",             "The enemies of your enemies" ),
            ( Cat.Respawners,  "Respawners",         "Spawners that constantly produce on a timer" ),
            ( Cat.ModSettings, "Mod Settings",       null )
        };
    }
    
    public static class RS_ResourceDefinitionTable
    {

        // Some resources have a bunch of variants, or super-long names ... or both.
        // This section lets you add a bunch of variants in a way that doesn't explode
        // the nicely-formatted resource table across 90 monitors :P
        
        private const string BirchTreeVariants =
            "Birch1(Clone)|Birch2(Clone)|Birch1_aut(Clone)|Birch2_aut(Clone)";
        
        private const string MudPileVariants =
            "mudpile_beacon(Clone)|mudpile2(Clone)|mudpile2";

        private const string SkeletalRemainsVariants =
            "Pickable_ForestCryptRemains01(Clone)|Pickable_ForestCryptRemains02(Clone)|Pickable_ForestCryptRemains03(Clone)|Pickable_ForestCryptRemains04(Clone)";

        private const string DungeonCryptLootVariants =
            "Pickable_ForestCryptRandom(Clone)|Pickable_SunkenCryptRandom(Clone)|Pickable_MountainCaveRandom(Clone)";

        private const string MistlandsDvExcavationVariants =
            "Mistlands_Excavation1(Clone)|Mistlands_Excavation2(Clone)";

        private const string MistlandsDvBaseVariants =
            "Mistlands_GuardTower1_new|Mistlands_GuardTower2_new|Mistlands_GuardTower3_new|Mistlands_Lighthouse1_new|Mistlands_Harbour1(Clone)";

        private const string SoftTissueVariants =
            "giant_brain(Clone)|dvergrprops_crate(Clone)";

        private const string AllTreasureChests =
            "TreasureChest_meadows(Clone)|TreasureChest_meadows_buried(Clone)|TreasureChest_blackforest(Clone)|" +
            "TreasureChest_fCrypt(Clone)|TreasureChest_forestcrypt(Clone)|TreasureChest_trollcave(Clone)|" +
            "TreasureChest_swamp(Clone)|TreasureChest_sunkencrypt(Clone)|TreasureChest_mountains(Clone)|" +
            "TreasureChest_heath(Clone)|TreasureChest_plains_stone(Clone)|TreasureChest_dvergrtown(Clone)|" +
            "TreasureChest_ashland_stone(Clone)|TreasureChest_charredfortress(Clone)";
            
        /// <summary>
        /// The master list of all trackable resources.
        /// Pro tip: disable word wrap in your editor. XD
        ///
        /// ID STABILITY: The 'id' parameter (first argument of every TrackResource
        /// call) is permanent once shipped. It is written to the player's config file
        /// as "Enable{id}" and "{id}Label". Renaming an id after release silently
        /// resets that resource to defaults for all existing users, with no warning.
        /// If a rename is truly necessary, a config migration path is required.
        /// </summary>
        public static List<ResourceDef> GetDefinitions()
        {
            return new List<ResourceDef>
            {
                //                id                           friendlyName                      parentName                                                 childName                                       gcName          ggcName        category           checkMPicked    filter                                   materialTarget    iconStrategy             iconHint                  enByDflt    objectNote
                //                                                                                                                                                                                          (gcName = grandchildName, ggcName = greatGrandchildName; shortened for column width)                                                                                            (enByDflt = enabledByDefault, shortened)
                //                                                                                                                                                                                                                                                            ("Filter.MH" = abbreviated "Filter.MaterialHint"; "Filter.CC" = "Filter.ChestContents"; "GGChild" = "Great Grandchild"; "GCFrags" = "Granchild Fragments")

                // General Resources
                TrackResource(    "Branches",                  "Branch",                         "Pickable_Branch(Clone)",                                  "model",                                        null,           null,          Cat.GeneralRes,    true,           null,                                    null,             Icon.Pickable,           null,                     false,      "For the very-early game; off by default (quite spammy)" ),
                TrackResource(    "Stones",                    "Stone",                          "Pickable_Stone(Clone)",                                   "model",                                        null,           null,          Cat.GeneralRes,    false,          null,                                    null,             Icon.Pickable,           null,                     false,      "Irrelevant once you have a pickaxe; off by default (also spammy)" ),
                TrackResource(    "Flint",                     "Flint",                          "Pickable_Flint(Clone)",                                   "model",                                        null,           null,          Cat.GeneralRes,    true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "HousesFarmsVillages",       "Free Wood!",                     "WoodHouse|WoodFarm1(Clone)|WoodVillage1(Clone)",          null,                                           null,           null,          Cat.GeneralRes,    false,          null,                                    null,             Icon.PinType,            "Icon1",                  true,       "Houses, farms and draugr villages. Pin will persist on the map even after all objects are destroyed" ),
                TrackResource(    "ShipWreck",                 "Shipwreck",                      "ShipWreck",                                               null,                                           null,           null,          Cat.GeneralRes,    false,          null,                                    null,             Icon.ObjectDB,           "FineWood",               true,       "Pin will persist after objects are destroyed. Sorry." ),
                TrackResource(    "MorgenHolePile",            "Morgen Hole Pile",               "morgenhole_pile",                                         null,                                           null,           null,          Cat.GeneralRes,    false,          null,                                    null,             Icon.PinType,            "Icon3",                  true,       "Destructible piles in putrid holes (Ashlands)" ),

                // Edibles
                TrackResource(    "RedMushrooms",              "Red Mushroom",                   "Pickable_Mushroom(Clone)",                                "visual",                                       null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "Raspberries",               "Raspberries",                    "RaspberryBush(Clone)",                                    null,                                           null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "Dandelions",                "Dandelion",                      "Pickable_Dandelion(Clone)",                               "visual",                                       null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     false,      "Not edible until The Bog Witch (Swamp); off by default" ),
                TrackResource(    "Blueberries",               "Blueberries",                    "BlueberryBush(Clone)",                                    null,                                           null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "YellowMushrooms",           "Yellow Mushroom",                "Pickable_Mushroom_yellow(Clone)",                         "visual",                                       null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "Thistle",                   "Thistle",                        "Pickable_Thistle(Clone)",                                 "visual",                                       "default",      null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "MeatPile",                  "Meat Pile",                      "Pickable_MeatPile(Clone)",                                null,                                           null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           "RottenMeat",             true,       "Found in frost caves and putrid holes" ),
                TrackResource(    "Cloudberries",              "Cloudberries",                   "CloudberryBush(Clone)",                                   null,                                           null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "JotunPuffs",                "Jotun Puffs",                    "Pickable_Mushroom_JotunPuffs(Clone)",                     "visual",                                       null,           null,          Cat.Edibles,       false,          null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "Magecap",                   "Magecap",                        "Pickable_Mushroom_Magecap(Clone)",                        "visual",                                       null,           null,          Cat.Edibles,       false,          null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "DVBarrelTastyMead",         "Dvergr Barrel",                  "dvergrprops_barrel(Clone)",                               null,                                           null,           null,          Cat.Edibles,       false,          null,                                    null,             Icon.ObjectDB,           "MeadTasty",              true,       "Source of tasty mead" ),
                TrackResource(    "RoyalJelly",                "Royal Jelly",                    "Pickable_RoyalJelly(Clone)",                              "Hide",                                         null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "VineberryCluster",          "Vineberry Cluster",              "VineAsh(Clone)",                                          "Berries",                                      null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "Fiddlehead",                "Fiddlehead",                     "Pickable_Fiddlehead(Clone)",                              "visual",                                       null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "PickableSmokePuff",         "Smoke Puff",                     "Pickable_SmokePuff(Clone)",                               null,                                           null,           null,          Cat.Edibles,       true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "VoltureEgg",                "Volture Egg",                    "Pickable_VoltureEgg(Clone)",                              "model",                                        null,           null,          Cat.Edibles,       false,          null,                                    null,             Icon.Pickable,           null,                     true,       null ),


                // Farmables
                TrackResource(    "BeehiveWild",               "Beehive",                        "Beehive(Clone)",                                          "Model",                                        null,           null,          Cat.Farmables,     false,          null,                                    null,             Icon.ObjectDB,           "QueenBee",               true,       "The naturally-occurring beehive" ),
                TrackResource(    "BeehiveBuilt",              "Honey",                          "piece_beehive(Clone)",                                    null,                                           null,           null,          Cat.Farmables,     false,          Filter.HoneyCount,                       null,             Icon.ObjectDB,           "Honey",                  true,       "Shows the amount of honey ready for picking from player-made beehives; only appears when value is 1 or greater" ),
                TrackResource(    "CarrotSeeds",               "Carrot Seeds",                   "Pickable_SeedCarrot(Clone)",                              "flower",                                       null,           null,          Cat.Farmables,     false,          null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "Carrots",                   "Carrot",                         "Pickable_Carrot(Clone)",                                  "carrot",                                       null,           null,          Cat.Farmables,     false,          Filter.NameExcludes("Seed"),             null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "TurnipSeeds",               "Turnip Seeds",                   "Pickable_SeedTurnip(Clone)",                              "flower",                                       null,           null,          Cat.Farmables,     false,          null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "Turnips",                   "Turnip",                         "Pickable_Turnip(Clone)",                                  "turnip",                                       null,           null,          Cat.Farmables,     false,          Filter.NameExcludes("Seed"),             null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "OnionSeedsInMtnChest",      "Onion Seeds",                    "TreasureChest_mountains(Clone)",                          null,                                           null,           null,          Cat.Farmables,     false,          Filter.CC("$item_onionseeds"),           null,             Icon.ObjectDB,           "OnionSeeds",             true,       "Natural (found in mountain chests)" ),
                TrackResource(    "OnionSeeds",                "Onion Seeds",                    "Pickable_SeedOnion(Clone)",                               "healthy_grown",                                null,           null,          Cat.Farmables,     false,          null,                                    null,             Icon.Pickable,           null,                     true,       "Grown by players" ),
                TrackResource(    "Onions",                    "Onion",                          "Pickable_Onion(Clone)",                                   "onion",                                        null,           null,          Cat.Farmables,     false,          Filter.NameExcludes("Seed"),             null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "BarleyBoth",                "Barley",                         "Pickable_Barley_Wild(Clone)|Pickable_Barley(Clone)",      "barley_sapling",                               null,           null,          Cat.Farmables,     false,          null,                                    null,             Icon.Pickable,           null,                     true,       "Includes both types (found in Fuling villages and grown by players)" ),
                TrackResource(    "FlaxBoth",                  "Flax",                           "Pickable_Flax_Wild(Clone)|Pickable_Flax(Clone)",          "ripe",                                         null,           null,          Cat.GeneralRes,    false,          null,                                    null,             Icon.Pickable,           null,                     true,       "Includes both types (found in Fuling villages and grown by players)" ),

                // Trees
                TrackResource(    "BeechTree",                 "Beech Tree",                     "Beech1(Clone)",                                           null,                                           null,           null,          Cat.Trees,         false,          null,                                    null,             Icon.ObjectDB,           "Wood",                   false,      "Incredibly abundant, best left off!" ),
                TrackResource(    "TreeStump",                 "Tree Stump",                     "stubbe(Clone)",                                           null,                                           null,           null,          Cat.Trees,         false,          null,                                    null,             Icon.ObjectDB,           "Wood",                   false,      "For the early game (stone/flint axes); off by default" ),
                TrackResource(    "BirchTreeAll",              "Birch Tree",                     BirchTreeVariants,                                         null,                                           null,           null,          Cat.Trees,         false,          null,                                    null,             Icon.ObjectDB,           "FineWood",               true,       "Found in the meadows and plains" ),
                TrackResource(    "OakTree",                   "Oak Tree",                       "Oak1(Clone)",                                             null,                                           null,           null,          Cat.Trees,         false,          null,                                    null,             Icon.ObjectDB,           "FineWood",               true,       null ),
                TrackResource(    "FirTree",                   "Fir Tree",                       "FirTree(Clone)",                                          null,                                           null,           null,          Cat.Trees,         false,          null,                                    null,             Icon.ObjectDB,           "Wood",                   false,      "Incredibly abundant, best left off" ),
                TrackResource(    "PineTree",                  "Pine Tree",                      "Pinetree_01(Clone)",                                      null,                                           null,           null,          Cat.Trees,         false,          null,                                    null,             Icon.ObjectDB,           "RoundLog",               false,      "More common than you realize; off by default" ),
                TrackResource(    "AncientTree",               "Ancient Tree",                   "SwampTree1(Clone)",                                       null,                                           null,           null,          Cat.Trees,         false,          null,                                    null,             Icon.ObjectDB,           "ElderBark",              true,       null ),
                TrackResource(    "YggaShoot",                 "Yggdrasil Shoot",                "YggaShoot",                                               null,                                           null,           null,          Cat.Trees,         false,          null,                                    null,             Icon.ObjectDB,           "YggdrasilWood",          true,       null ),
                TrackResource(    "ScorchedTree",              "Scorched Tree",                  "AshlandsTree",                                            null,                                           null,           null,          Cat.Trees,         false,          null,                                    null,             Icon.ObjectDB,           "Blackwood",              true,       null ),

                // Minable objects, some of which disappear (replaced by fragmented meshes) when hit
                TrackResource(    "Copper",                    "Copper Deposit",                 "rock4_copper(Clone)",                                     null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.ObjectDB,           "CopperOre",              true,       null ),
                TrackResource(    "Tin",                       "Tin Deposit",                    "MineRock_Tin(Clone)",                                     null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.DropOnDestroyed,    null,                     true,       null ),
                TrackResource(    "AbyssalBarnacle",           "Abyssal Barnacle",               "Leviathan(Clone)",                                        "visual",                                       "minestuff",    "Barnacle",    Cat.Minables,      false,          null,                                    MT.GGChild,       Icon.ObjectDB,           "Chitin",                 true,       "Source of chitin" ),
                TrackResource(    "MudPile",                   "Muddy Scrap Pile",               MudPileVariants,                                           null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.ObjectDB,           "IronScrap",              true,       "Detects piles inside and outside crypts" ),
                TrackResource(    "Silver",                    "Silver Vein",                    "silvervein(Clone)",                                       null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.ObjectDB,           "SilverOre",              true,       null ),
                TrackResource(    "Obsidian",                  "Obsidian Deposit",               "MineRock_Obsidian(Clone)",                                null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.DropOnDestroyed,    null,                     false,      "Off by default (incredibly abundant and easy to find)" ),
                TrackResource(    "AncientArmour",             "Ancient Armour",                 "giant_helmet",                                            null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.PinType,            "Icon2",                  true,       "Generic 'hammer' icon (drops both copper and iron scraps)" ),
                TrackResource(    "AncientSword",              "Ancient Sword",                  "giant_sword",                                             null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.PinType,            "Icon2",                  true,       "Generic 'hammer' icon (drops both copper and iron scraps)" ),
                TrackResource(    "GiantSkull",                "Giant Skull",                    "giant_skull(Clone)",                                      null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.ObjectDB,           "BlackMarble",            true,       null ),
                TrackResource(    "SoftTissue",                "Soft Tissue",                    SoftTissueVariants,                                        null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.ObjectDB,           "Softtissue",             true,       "Marks Dvergr crates and deposits found inside giant skulls" ),
                TrackResource(    "GiantRibs",                 "Giant Ribs",                     "giant_ribs(Clone)",                                       null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.ObjectDB,           "BlackMarble",            true,       null ),
                TrackResource(    "FlametalSpireFrags",        "Flametal Ore",                   "LeviathanLava(Clone)",                                    "visual",                                       "minestuff",    "default",     Cat.Minables,      false,          null,                                    MT.GGChild,       Icon.ObjectDB,           "FlametalOreNew",         true,       "Natural deposits: a spiral of 27 fragments by default" ),
                TrackResource(    "FlamsInDvCrate",            "Flametal Ore",                   "dvergrprops_crate_ashlands(Clone)",                       null,                                           null,           null,          Cat.Minables,      false,          null,                                    null,             Icon.ObjectDB,           "FlametalOreNew",         true,       "'Free flams!' found in Dvergr crates" ),
                TrackResource(    "FlamsInCharChest",          "Flametal Ore",                   "TreasureChest_charredfortress(Clone)",                    null,                                           null,           null,          Cat.Minables,      false,          Filter.CC("$item_flametalore"),          null,             Icon.ObjectDB,           "FlametalOreNew",         true,       "'Free flams!' found in chests of charred fortresses" ),

                // Fragment-based deposits: one pin per active child fragment, position at mesh bounds center
                TrackResource(    "CopperFragments",           "Copper Fragment",                "___MineRock5 m_meshFilter",                               "Rock4_cell",                                   null,           null,          Cat.Fragments,     false,          Filter.MH("rock1_copper"),               MT.Child,         Icon.ObjectDB,           "CopperOre",              false,      "130 pins per deposit, can get laggy" ),
                TrackResource(    "MudPileFragments",          "Muddy Scrap Fragment",           "___MineRock5 m_meshFilter",                               "Sphere",                                       null,           null,          Cat.Fragments,     false,          Filter.MH("mudpile"),                    MT.Child,         Icon.ObjectDB,           "IronScrap",              false,      "20-30 pins per pile; may induce frustration (indoor piles are impossible to mine 100%)" ),
                TrackResource(    "SilverFragments",           "Silver Vein Fragment",           "___MineRock5 m_meshFilter",                               "SilverVein_cell",                              null,           null,          Cat.Fragments,     false,          Filter.MH("rock3_silver"),               MT.Child,         Icon.ObjectDB,           "SilverOre",              false,      "90 pins per new deposit, can get laggy" ),
                TrackResource(    "AncientArmourFragments",    "Ancient Armour Fragment",        "___MineRock5 m_meshFilter",                               "Helmet1_Destruction",                          null,           null,          Cat.Fragments,     false,          Filter.MH("GiantRustHelm_mat"),          MT.GCFrags,       Icon.PinType,            "Icon3",                  true,       "33 pins per helmet; generic dot icon (drops both copper and iron scraps)" ),
                TrackResource(    "AncientSwordFragments",     "Ancient Sword Fragment",         "___MineRock5 m_meshFilter",                               "Sword_Hilt_Destruction",                       null,           null,          Cat.Fragments,     false,          Filter.MH("GiantRustSword_mat"),         MT.GCFrags,       Icon.PinType,            "Icon3",                  true,       "15 pins per sword; generic dot icon (drops both copper and iron scraps)" ),
                TrackResource(    "SkullFragments",            "Skull Fragment",                 "___MineRock5 m_meshFilter",                               "SkullTestfractured",                           null,           null,          Cat.Fragments,     false,          Filter.MH("giant_skeleton_exterior"),    MT.GCFrags,       Icon.ObjectDB,           "BlackMarble",            false,      "130 pins per skull, only use when desperate for more marble" ),
                TrackResource(    "BrainFragments",            "Soft Tissue Fragment",           "___MineRock5 m_meshFilter",                               "BrainTestFractured",                           null,           null,          Cat.Fragments,     false,          Filter.MH("giant_brain"),                MT.GCFrags,       Icon.ObjectDB,           "Softtissue",             false,      "130 pins per deposit, can get laggy" ),
                TrackResource(    "RibFragments",              "Rib Fragment",                   "___MineRock5 m_meshFilter",                               "RibsTestFractured",                            null,           null,          Cat.Fragments,     false,          Filter.MH("giant_skeleton_exterior"),    MT.GCFrags,       Icon.ObjectDB,           "BlackMarble",            false,      "132 pins per ribcage, only use when desperate for more marble" ),

                // Materials
                TrackResource(    "SurtlingCores",             "Surtling Core",                  "Pickable_SurtlingCoreStand(Clone)",                       null,                                           null,           null,          Cat.Materials,     true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "GuckSack",                  "Guck Sack",                      "GuckSack(Clone)|GuckSack_small(Clone)",                   null,                                           null,           null,          Cat.Materials,     false,          null,                                    null,             Icon.ObjectDB,           "Guck",                   true,       null ),
                TrackResource(    "FenrisHair1",               "Fenris Hair",                    "hanging_hairstrands(Clone)",                              null,                                           null,           null,          Cat.Materials,     true,           null,                                    null,             Icon.ObjectDB,           "WolfHairBundle",         true,       null ),
                TrackResource(    "FenrisHair2",               "Fenris Hair",                    "fenrirhide_hanging(Clone)",                               null,                                           null,           null,          Cat.Materials,     false,          null,                                    null,             Icon.ObjectDB,           "WolfHairBundle",         true,       "Yes, two separate Fenris Hair items ... annoying but unavoidable" ),
                TrackResource(    "MountainCaveCrystal",       "Crystal",                        "Pickable_MountainCaveCrystal",                            null,                                           null,           null,          Cat.Materials,     true,           null,                                    null,             Icon.ObjectDB,           "Crystal",                true,       null ),
                TrackResource(    "TarBoth",                   "Tar",                            "Pickable_Tar(Clone)|Pickable_TarBig(Clone)",              null,                                           null,           null,          Cat.Materials,     false,          null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "AncientRoot",               "Ancient Root",                   "YggdrasilRoot(Clone)",                                    null,                                           null,           null,          Cat.Materials,     false,          null,                                    null,             Icon.ObjectDB,           "Sap",                    true,       "Source of sap" ),
                TrackResource(    "BlackCores",                "Black Core",                     "Pickable_BlackCoreStand(Clone)",                          "visual",                                       null,           null,          Cat.Materials,     true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "DvergrExtractor",           "Dvergr Extractor",               "dvergrprops_crate_long(Clone)",                           null,                                           null,           null,          Cat.Materials,     false,          null,                                    null,             Icon.ObjectDB,           "DvergrNeedle",           true,       null ),
                TrackResource(    "BlueJute",                  "Blue Jute",                      "dvergrprops_banner(Clone)|dvergrprops_curtain(Clone)",    null,                                           null,           null,          Cat.Materials,     false,          null,                                    null,             Icon.ObjectDB,           "JuteBlue",               true,       null ),
                TrackResource(    "RedJute",                   "Red Jute",                       "cloth_hanging_long(Clone)",                               null,                                           null,           null,          Cat.Materials,     false,          null,                                    null,             Icon.ObjectDB,           "JuteRed",                true,       null ),
                TrackResource(    "MoltenCores",               "Molten Core",                    "Pickable_MoltenCoreStand(Clone)",                         null,                                           null,           null,          Cat.Materials,     true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "UnstableLavaRock",          "Unstable Lava Rock",             "UnstableLavaRock(Clone)",                                 null,                                           null,           null,          Cat.Materials,     false,          null,                                    null,             Icon.ObjectDB,           "ProustitePowder",        true,       "Source of proustite powder. Also a tripping hazard." ),
                TrackResource(    "PickableSulfurRock",        "Sulfur Rock",                    "Pickable_SulfurRock(Clone)",                              null,                                           null,           null,          Cat.Materials,     false,          null,                                    null,             Icon.DropOnDestroyed,    null,                     true,       "Pickable, if you can fly" ),

                // Valuables and Misc
                TrackResource(    "TreasureChestALL",          "Chest",                          AllTreasureChests,                                         null,                                           null,           null,          Cat.Valuables,     false,          Filter.CC(),                             null,             Icon.PinType,            "Icon3",                  true,       null ),
                TrackResource(    "SilvNeckInMeadChest",       "Silver Necklace",                "TreasureChest_meadows_buried(Clone)",                     null,                                           null,           null,          Cat.Valuables,     false,          Filter.CC("$item_silvernecklace"),       null,             Icon.ObjectDB,           "SilverNecklace",         true,       "ONLY the ones contained in buried meadows chests" ),
                TrackResource(    "SkeletalRemains",           "Skeletal Remains",               SkeletalRemainsVariants,                                   "crypt_skeleton_pile|crypt_skeleton_laying",    null,           null,          Cat.Valuables,     false,          null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "GreydwarfBarrel",           "Greydwarf Barrel",               "barrell(Clone)",                                          null,                                           null,           null,          Cat.Valuables,     false,          null,                                    null,             Icon.PinType,            "Icon3",                  true,       "Barrels found near Greydwarf houses; generic icon (contain a variety of items)" ),
                TrackResource(    "DungeonCryptLoot",          "Dungeon Loot",                   DungeonCryptLootVariants,                                  null,                                           null,           null,          Cat.Valuables,     false,          null,                                    null,             Icon.PickableItem,       null,                     true,       "Includes a wide variety of items (coins, rubies, pearls, withered bones, meat piles, etc). PLEASE NOTE: labels for these are automatic and cannot be customized, sorry!" ),
                TrackResource(    "DvergrMineCoins",           "Coin Pile",                      "Pickable_DvergrMineTreasure(Clone)",                      null,                                           null,           null,          Cat.Valuables,     false,          null,                                    null,             Icon.Pickable,           null,                     true,       "Coin piles inside infested mines; number of coins is determined randomly at time of picking. Schrodinger's wallet." ),
                TrackResource(    "DvergrLantern",             "Dvergr Lantern",                 "Pickable_DvergrLantern(Clone)",                           null,                                           null,           null,          Cat.Valuables,     false,          null,                                    null,             Icon.ObjectDB,           "Lantern",                true,       null ),
                TrackResource(    "AsksvinCarrion",            "Asksvin Carrion",                "asksvin_carrion",                                         null,                                           null,           null,          Cat.Valuables,     false,          null,                                    null,             Icon.ObjectDB,           "AsksvinCarrionSkull",    true,       null ),
                TrackResource(    "PickablePotShard",          "Pot Shard",                      "Pickable_Pot_Shard(Clone)",                               null,                                           null,           null,          Cat.Valuables,     false,          null,                                    null,             Icon.ObjectDB,           "Pot_Shard_Green",        true,       null ),
                TrackResource(    "AncientPot",                "Ancient Pot",                    "ashland_pot*",                                            null,                                           null,           null,          Cat.Valuables,     false,          null,                                    null,             Icon.ObjectDB,           "Pot_Shard_Green",        true,       null ),
                TrackResource(    "DyrnBladeFragment",         "Dyrnwyn Blade Fragment",         "Pickable_Swordpiece2(Clone)",                             null,                                           null,           null,          Cat.Valuables,     true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "DyrnTipFragment",           "Dyrnwyn Tip Fragment",           "Pickable_Swordpiece3(Clone)",                             null,                                           null,           null,          Cat.Valuables,     true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),

                // Dungeon Entrances
                TrackResource(    "BurialChambers",            "Burial Chambers",                "Crypt",                                                   "Gateway",                                      null,           null,          Cat.Dungeons,      false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "TrollCave",                 "Troll Cave",                     "TrollCave",                                               "Gateway",                                      null,           null,          Cat.Dungeons,      false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "SwampCrypt",                "Swamp Crypt",                    "SunkenCrypt",                                             "exterior",                                     "Gateway",      null,          Cat.Dungeons,      false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "FrostCave",                 "Frost Cave",                     "MountainCave",                                            "Gateway",                                      null,           null,          Cat.Dungeons,      false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "InfestedMine",              "Infested Mine",                  "Mistlands_DvergrTownEntrance",                            "Gateway",                                      null,           null,          Cat.Dungeons,      false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "PutridHole",                "Putrid Hole",                    "MorgenHole",                                              "Gateway",                                      null,           null,          Cat.Dungeons,      false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "CharredFortress",           "Charred Fortress",               "CharredFortress(Clone)",                                  "fort",                                         null,           null,          Cat.Dungeons,      false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       "Technically not a 'dungeon' but ... y'know" ),

                // Vegvisirs
                TrackResource(    "DragonEggs",                "Dragon Egg",                     "Pickable_DragonEgg(Clone)",                               "visual",                                       null,           null,          Cat.Vegvisirs,     true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "FulingTotems",              "Fuling Totem",                   "goblin_totempole(Clone)",                                 null,                                           null,           null,          Cat.Vegvisirs,     true,           null,                                    null,             Icon.Pickable,           null,                     true,       null ),
                TrackResource(    "SealbreakerFragment",       "Sealbreaker Fragment",           "blackmarble_altar_crystal(Clone)",                        null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.ObjectDB,           "DvergrKeyFragment",      true,       null ),
                TrackResource(    "CharBellFragment",          "Bell Fragment",                  "Charred_altar_bellfragment(Clone)",                       null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.ObjectDB,           "BellFragment",           true,       null ),
                TrackResource(    "VegEikthyr",                "Vegvisir Eikthyr",               "Vegvisir_Eikthyr",                                        null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.PinType,            "Icon9",                  true,       null ),
                TrackResource(    "VegGDKing",                 "Vegvisir The Elder",             "Vegvisir_GDKing",                                         null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.PinType,            "Icon9",                  true,       null ),
                TrackResource(    "VegBonemass",               "Vegvisir Bonemass",              "Vegvisir_Bonemass",                                       null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.PinType,            "Icon9",                  true,       null ),
                TrackResource(    "VegDragonQueen",            "Vegvisir Moder",                 "Vegvisir_DragonQueen",                                    null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.PinType,            "Icon9",                  true,       null ),
                TrackResource(    "VegGoblinKing",             "Vegvisir Yagluth",               "Vegvisir_GoblinKing",                                     null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.PinType,            "Icon9",                  true,       null ),
                TrackResource(    "VegSeekerQueen",            "Vegvisir The Queen",             "Vegvisir_SeekerQueen",                                    null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.PinType,            "Icon9",                  true,       null ),
                TrackResource(    "VegFader",                  "Vegvisir Fader",                 "Vegvisir_Fader",                                          null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.PinType,            "Icon9",                  true,       null ),
                TrackResource(    "Veg_pl_of_myst_1",          "Vegvisir Place of Mystery 1",    "Vegvisir_placeofmystery",                                 null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.PinType,            "Icon9",                  true,       null ),
                TrackResource(    "Veg_pl_of_myst_2",          "Vegvisir Place of Mystery 2",    "Vegvisir_placeofmystery_2",                               null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.PinType,            "Icon9",                  true,       null ),
                TrackResource(    "Veg_pl_of_myst_3",          "Vegvisir Place of Mystery 3",    "Vegvisir_placeofmystery_3",                               null,                                           null,           null,          Cat.Vegvisirs,     false,          null,                                    null,             Icon.PinType,            "Icon9",                  true,       null ),

                // Allies
                TrackResource(    "MistlandsDVExcv",           "Dvergr Excavation",              MistlandsDvExcavationVariants,                             null,                                           null,           null,          Cat.Allies,        false,          null,                                    null,             Icon.PinType,            "Icon1",                  true,       "Excludes 'Excavation 3' which is overrun by seekers. You're welcome." ),
                TrackResource(    "MistlandsDVBase",           "Dvergr Base (Mistlands)",        MistlandsDvBaseVariants,                                   null,                                           null,           null,          Cat.Allies,        false,          null,                                    null,             Icon.PinType,            "Icon1",                  true,       "Includes guard towers, lighthouses and harbours" ),
                TrackResource(    "AshlandsDVBase",            "Dvergr Base (Ashlands)",         "CharredTowerRuins1_dvergr",                               null,                                           null,           null,          Cat.Allies,        false,          null,                                    null,             Icon.PinType,            "Icon1",                  true,       null ),

                // Respawners
                TrackResource(    "GreydwarfSpawner",          "Greydwarf Nest",                 "Spawner_GreydwarfNest(Clone)",                            null,                                           null,           null,          Cat.Respawners,    false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       "Endless source of greydwarf eyes" ),
                TrackResource(    "SkeletonSpawner",           "Evil Bone Pile",                 "BonePileSpawner(Clone)",                                  null,                                           null,           null,          Cat.Respawners,    false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "SkeletonSpawnpoint",        "Skeleton Spawnpoint",            "Spawner_Skeleton_respawn_30(Clone)",                      null,                                           null,           null,          Cat.Respawners,    false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       "30-minute skeleton respawner" ),
                TrackResource(    "DraugrSpawner",             "Body Pile",                      "Spawner_DraugrPile(Clone)",                               null,                                           null,           null,          Cat.Respawners,    false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       "Endless source of entrails and rare Draugr Elite Trophies" ),
                TrackResource(    "SurtlingSpawnpoint",        "Surtling Spawnpoint",            "Spawner_imp_respawn(Clone)",                              null,                                           null,           null,          Cat.Respawners,    false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "BlobTarSpawner",            "Growth Spawnpoint",              "Spawner_BlobTar_respawn_30(Clone)",                       null,                                           null,           null,          Cat.Respawners,    false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "CharredSpawner",            "Monument of Torment",            "Spawner_CharredStone(Clone)",                             null,                                           null,           null,          Cat.Respawners,    false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "CharredSpawnerElite",       "Monument of Torment Elite",      "Spawner_CharredStone_Elite(Clone)",                       null,                                           null,           null,          Cat.Respawners,    false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
                TrackResource(    "MorgenSpawner",             "Morgen Spawner",                 "Spawner_Morgen_wakeup(Clone)",                            null,                                           null,           null,          Cat.Respawners,    false,          null,                                    null,             Icon.PinType,            "Icon6",                  true,       null ),
            };
        }
        
        /* TEMPLATE; use as a starting point for adding new resources, do not remove!
                TrackResource(    "MODINTERNALID",             "FRIENDLYNAME",                   "OBJECTNAME(Clone)",                                       null,                                           null,           null,          Cat.CATEGORYHERE,  false,          null,                                    null,             Icon.ObjectDB,           "NAMEOFDROPPEDOBJECT",    true,       null ),
        */
        
        // ============================================================================
        // TRACKRESOURCE HELPER
        // Thin wrapper around ResourceDef initialization.
        // Keeps each table row to a single line. Don't look directly at it.
        // ============================================================================
        
        private static ResourceDef TrackResource(
            string id,
            string friendlyName,
            string parentName,
            string childName,
            string grandchildName,
            string greatGrandchildName,
            string category,
            bool   checkMPicked,
            Filter filter,
            MT?    materialTarget,
            Icon   iconStrategy,
            string iconHint,
            bool   enabledByDefault,
            string note)
        {
            return new ResourceDef
            {
                Id                    = id,
                FriendlyName          = friendlyName,
                ParentName            = parentName,
                ChildName             = childName,
                GrandchildName        = grandchildName,
                GreatGrandchildName   = greatGrandchildName,
                Category              = category,
                CheckMPicked          = checkMPicked,
                ResourceFilter        = filter,
                MaterialTarget        = materialTarget,
                IconStrategy          = iconStrategy,
                IconHint              = iconHint,
                EnabledByDefault      = enabledByDefault,
                Note                  = note,
            };
        }
    }
}