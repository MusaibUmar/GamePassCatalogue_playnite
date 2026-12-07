using System.Collections.Generic;

namespace GamePassCatalogue
{
    // Shapes of the API files (snake_case to match the JSON). Served by brainlesswarrior.lunaplaynite.workers.dev:
    //   /gamepass/<COUNTRY>.json  one country's games (plans, platforms, dates)
    //   /gamepass/games.json      every game's details, once for all countries

    public class MarketFile
    {
        public string market { get; set; }
        public string scraped_at { get; set; }
        public List<MarketGame> games { get; set; }
    }

    public class MarketGame
    {
        public string id { get; set; }                 // Microsoft Store product id, e.g. 9NB9DVK9HXVF
        public string title { get; set; }
        public string url { get; set; }                // xbox.com store page in this country's language
        public List<string> tiers { get; set; }        // essential | premium | ultimate | pc_game_pass (empty while coming)
        public List<string> platforms { get; set; }    // console | pc | cloud
        public List<string> collections { get; set; }  // day_one | ea_play | ubisoft_plus
        public bool coming { get; set; }               // announced, not in Game Pass yet
        public string arriving_on { get; set; }        // yyyy-MM-dd, when known
        public bool leaving { get; set; }
        public string last_day { get; set; }           // yyyy-MM-dd: last day in Game Pass
        public string added_at { get; set; }           // first seen (null = there before tracking began)
    }

    public class GameDetails
    {
        public string title { get; set; }
        public string description { get; set; }        // plain text, \n line breaks
        public string short_description { get; set; }
        public List<string> genres { get; set; }
        public string developer { get; set; }
        public string publisher { get; set; }
        public string release_date { get; set; }       // ISO; year 9998 = unknown
        public Dictionary<string, AgeRating> age_ratings { get; set; }  // by board: ESRB, PEGI, USK, IARC ...
        public int? minimum_age { get; set; }          // Microsoft's own age for the game
        public List<string> features { get; set; }     // e.g. SinglePlayer, XblOnlineMultiPlayer, Capability4k
        public bool? xbox_series_optimized { get; set; }
        public Images images { get; set; }
        public UserRating user_rating { get; set; }
    }

    public class AgeRating
    {
        public string rating { get; set; }             // e.g. "M", "16"
        public List<string> descriptors { get; set; }  // Microsoft's codes, e.g. "BloGor", "IntVio"
    }

    public class Images
    {
        public string poster { get; set; }             // 2:3 cover
        public string boxart { get; set; }             // square
        public string superheroart { get; set; }       // 16:9, no title
        public string titledheroart { get; set; }      // 16:9 with the title
    }

    public class UserRating
    {
        public double? average { get; set; }   // 1-5 stars (0 with no ratings)
        public int? count { get; set; }
    }
}
