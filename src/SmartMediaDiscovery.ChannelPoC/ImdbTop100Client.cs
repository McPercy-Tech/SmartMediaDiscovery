using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Fixed IMDb Top 100 chart snapshot (1 November 2026).
    /// The snapshot is transcribed from the dated public chart mirror linked in the README.
    /// IMDb itself remains the owner of the chart; this local list avoids a runtime scrape.
    /// </summary>
    internal static class ImdbTop100Client
    {
        public const string SnapshotDate = "01.11.2026";
        private static readonly ImdbTop100Entry[] Entries =
        {
            new ImdbTop100Entry(1, "tt0111161", "The Shawshank Redemption", 1994),
            new ImdbTop100Entry(2, "tt0068646", "The Godfather", 1972),
            new ImdbTop100Entry(3, "tt0468569", "The Dark Knight", 2008),
            new ImdbTop100Entry(4, "tt0071562", "The Godfather: Part II", 1974),
            new ImdbTop100Entry(5, "tt0167260", "The Lord of the Rings: The Return of the King", 2003),
            new ImdbTop100Entry(6, "tt0050083", "12 Angry Men", 1957),
            new ImdbTop100Entry(7, "tt0108052", "Schindler's List", 1993),
            new ImdbTop100Entry(8, "tt0120737", "The Lord of the Rings: The Fellowship of the Ring", 2001),
            new ImdbTop100Entry(9, "tt0110912", "Pulp Fiction", 1994),
            new ImdbTop100Entry(10, "tt0167261", "The Lord of the Rings: The Two Towers", 2002),
            new ImdbTop100Entry(11, "tt0060196", "Il buono, il brutto, il cattivo", 1966),
            new ImdbTop100Entry(12, "tt0109830", "Forrest Gump", 1994),
            new ImdbTop100Entry(13, "tt1375666", "Inception", 2010),
            new ImdbTop100Entry(14, "tt0137523", "Fight Club", 1999),
            new ImdbTop100Entry(15, "tt0080684", "Star Wars: Episode V - The Empire Strikes Back", 1980),
            new ImdbTop100Entry(16, "tt0133093", "The Matrix", 1999),
            new ImdbTop100Entry(17, "tt0816692", "Interstellar", 2014),
            new ImdbTop100Entry(18, "tt0099685", "Goodfellas", 1990),
            new ImdbTop100Entry(19, "tt0073486", "One Flew Over the Cuckoo's Nest", 1975),
            new ImdbTop100Entry(20, "tt0114369", "Se7en", 1995),
            new ImdbTop100Entry(21, "tt0038650", "It's a Wonderful Life", 1946),
            new ImdbTop100Entry(22, "tt0102926", "The Silence of the Lambs", 1991),
            new ImdbTop100Entry(23, "tt0120815", "Saving Private Ryan", 1998),
            new ImdbTop100Entry(24, "tt0047478", "Shichinin no samurai", 1954),
            new ImdbTop100Entry(25, "tt0120689", "The Green Mile", 1999),
            new ImdbTop100Entry(26, "tt0317248", "Cidade de Deus", 2002),
            new ImdbTop100Entry(27, "tt0118799", "La Vita è bella", 1997),
            new ImdbTop100Entry(28, "tt0103064", "Terminator 2: Judgment Day", 1991),
            new ImdbTop100Entry(29, "tt0088763", "Back to the Future", 1985),
            new ImdbTop100Entry(30, "tt0076759", "Star Wars", 1977),
            new ImdbTop100Entry(31, "tt0245429", "Sen to Chihiro no kamikakushi", 2001),
            new ImdbTop100Entry(32, "tt0172495", "Gladiator", 2000),
            new ImdbTop100Entry(33, "tt0253474", "The Pianist", 2002),
            new ImdbTop100Entry(34, "tt6019206", "Kill Bill: The Whole Bloody Affair", 2006),
            new ImdbTop100Entry(35, "tt6751668", "Gisaengchung", 2019),
            new ImdbTop100Entry(36, "tt0095327", "Hotaru no haka", 1988),
            new ImdbTop100Entry(37, "tt0056058", "Seppuku", 1962),
            new ImdbTop100Entry(38, "tt0110357", "The Lion King", 1994),
            new ImdbTop100Entry(39, "tt0054215", "Psycho", 1960),
            new ImdbTop100Entry(40, "tt0407887", "The Departed", 2006),
            new ImdbTop100Entry(41, "tt2582802", "Whiplash", 2014),
            new ImdbTop100Entry(42, "tt0482571", "The Prestige", 2006),
            new ImdbTop100Entry(43, "tt0120586", "American History X", 1998),
            new ImdbTop100Entry(44, "tt9362722", "Spider-Man: Across the Spider-Verse", 2023),
            new ImdbTop100Entry(45, "tt0095765", "Nuovo Cinema Paradiso", 1988),
            new ImdbTop100Entry(46, "tt0110413", "Léon", 1994),
            new ImdbTop100Entry(47, "tt0034583", "Casablanca", 1942),
            new ImdbTop100Entry(48, "tt1675434", "Intouchables", 2011),
            new ImdbTop100Entry(49, "tt0114814", "The Usual Suspects", 1995),
            new ImdbTop100Entry(50, "tt1853728", "Django Unchained", 2012),
            new ImdbTop100Entry(51, "tt0078748", "Alien", 1979),
            new ImdbTop100Entry(52, "tt0047396", "Rear Window", 1954),
            new ImdbTop100Entry(53, "tt0027977", "Modern Times", 1936),
            new ImdbTop100Entry(54, "tt0064116", "C'era una volta il West", 1968),
            new ImdbTop100Entry(55, "tt0910970", "WALL·E", 2008),
            new ImdbTop100Entry(56, "tt0021749", "City Lights", 1931),
            new ImdbTop100Entry(57, "tt0078788", "Apocalypse Now", 1979),
            new ImdbTop100Entry(58, "tt4154756", "Avengers: Infinity War", 2018),
            new ImdbTop100Entry(59, "tt0209144", "Memento", 2000),
            new ImdbTop100Entry(60, "tt15239678", "Dune: Part Two", 2024),
            new ImdbTop100Entry(61, "tt0082971", "Raiders of the Lost Ark", 1981),
            new ImdbTop100Entry(62, "tt4633694", "Spider-Man: Into the Spider-Verse", 2018),
            new ImdbTop100Entry(63, "tt0405094", "Das Leben der Anderen", 2006),
            new ImdbTop100Entry(64, "tt33764258", "The Odyssey", 2026),
            new ImdbTop100Entry(65, "tt0043014", "Sunset Blvd.", 1950),
            new ImdbTop100Entry(66, "tt0051201", "Witness for the Prosecution", 1957),
            new ImdbTop100Entry(67, "tt0050825", "Paths of Glory", 1957),
            new ImdbTop100Entry(68, "tt0361748", "Inglourious Basterds", 2009),
            new ImdbTop100Entry(69, "tt0081505", "The Shining", 1980),
            new ImdbTop100Entry(70, "tt0032553", "The Great Dictator", 1940),
            new ImdbTop100Entry(71, "tt0090605", "Aliens", 1986),
            new ImdbTop100Entry(72, "tt0057565", "Tengoku to jigoku", 1963),
            new ImdbTop100Entry(73, "tt23849204", "12th Fail", 2023),
            new ImdbTop100Entry(74, "tt4154796", "Avengers: Endgame", 2019),
            new ImdbTop100Entry(75, "tt0119217", "Good Will Hunting", 1997),
            new ImdbTop100Entry(76, "tt2380307", "Coco", 2017),
            new ImdbTop100Entry(77, "tt0114709", "Toy Story", 1995),
            new ImdbTop100Entry(78, "tt1345836", "The Dark Knight Rises", 2012),
            new ImdbTop100Entry(79, "tt0086879", "Amadeus", 1984),
            new ImdbTop100Entry(80, "tt5311514", "Kimi no na wa.", 2016),
            new ImdbTop100Entry(81, "tt1187043", "3 Idiots", 2009),
            new ImdbTop100Entry(82, "tt0112573", "Braveheart", 1995),
            new ImdbTop100Entry(83, "tt0082096", "Das Boot", 1981),
            new ImdbTop100Entry(84, "tt0119698", "Mononoke-hime", 1997),
            new ImdbTop100Entry(85, "tt0364569", "Oldeuboi", 2003),
            new ImdbTop100Entry(86, "tt0057012", "Dr. Strangelove or: How I Learned to Stop Worrying and Love the Bomb", 1964),
            new ImdbTop100Entry(87, "tt0169547", "American Beauty", 1999),
            new ImdbTop100Entry(88, "tt33175825", "Shingeki no Kyojin: The Last Attack", 2024),
            new ImdbTop100Entry(89, "tt8267604", "Capharnaüm", 2018),
            new ImdbTop100Entry(90, "tt0045152", "Singin' in the Rain", 1952),
            new ImdbTop100Entry(91, "tt0087843", "Once Upon a Time in America", 1984),
            new ImdbTop100Entry(92, "tt7286456", "Joker", 2019),
            new ImdbTop100Entry(93, "tt0435761", "Toy Story 3", 2010),
            new ImdbTop100Entry(94, "tt0086190", "Star Wars: Episode VI - Return of the Jedi", 1983),
            new ImdbTop100Entry(95, "tt0091251", "Idi i smotri", 1985),
            new ImdbTop100Entry(96, "tt0180093", "Requiem for a Dream", 2000),
            new ImdbTop100Entry(97, "tt1255953", "Incendies", 2010),
            new ImdbTop100Entry(98, "tt0044741", "Ikiru", 1952),
            new ImdbTop100Entry(99, "tt2106476", "Jagten", 2012),
            new ImdbTop100Entry(100, "tt0338013", "Eternal Sunshine of the Spotless Mind", 2004),
        };

        public static IList<ImdbTop100Entry> All
        {
            get { return Entries; }
        }

        public static DiscoveryResponse CreateFallbackResponse()
        {
            return new DiscoveryResponse
            {
                TotalResults = Entries.Length,
                Results = Entries.Select(CreateFallbackMovie).ToList()
            };
        }

        public static DiscoveryMovie CreateFallbackMovie(ImdbTop100Entry entry)
        {
            return new DiscoveryMovie
            {
                Title = entry.Title,
                OriginalTitle = entry.Title,
                Year = entry.Year,
                // Do not use an IMDb URL as a fake synopsis. Emby receives the clean title
                // and IMDb provider ID and can retrieve the actual plot from TMDb/TVDB.
                Overview = null,
                Ids = new DiscoveryMovieIds { Imdb = entry.ImdbId, Trakt = 0 },
                SourceId = "imdb-" + entry.ImdbId,
                SourceRank = entry.Rank,
                SourceName = "IMDb Top 100"
            };
        }

        public static string BuildValuesClause()
        {
            var rows = new List<string>(Entries.Length);
            foreach (var entry in Entries)
                rows.Add("(" + entry.Rank.ToString(CultureInfo.InvariantCulture) + " \"" + entry.ImdbId + "\")");
            return string.Join("\n", rows);
        }
    }

    internal sealed class ImdbTop100Entry
    {
        public ImdbTop100Entry(int rank, string imdbId, string title, int year)
        {
            Rank = rank;
            ImdbId = imdbId;
            Title = title;
            Year = year;
        }
        public int Rank { get; private set; }
        public string ImdbId { get; private set; }
        public string Title { get; private set; }
        public int Year { get; private set; }
    }
}
