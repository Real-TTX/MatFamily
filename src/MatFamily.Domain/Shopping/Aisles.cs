using System.Globalization;
using System.Text;

namespace MatFamily.Domain.Shopping;

/// <summary>The groups of a shopping list, in the order one walks through a shop. The numbers are stored.</summary>
public enum Aisle
{
    Other = 0,
    Produce = 1,
    Bakery = 2,
    Dairy = 3,
    Meat = 4,
    Frozen = 5,
    Pantry = 6,
    Sweets = 7,
    Drinks = 8,
    Household = 9,
    Care = 10,
    Baby = 11,
    Pets = 12,
}

/// <summary>
/// Which group an entry of a shopping list belongs to, from its words (German and English): "2 l Milch" stands with the cheese, "Kokosmilch" does not. The longest word that
/// matches wins, so a compound finds its own entry before the one it ends with. A person's own choice is kept by the list, this is only the first guess.
/// </summary>
public static class Aisles
{
    public static IReadOnlyList<Aisle> InOrder { get; } =
        [Aisle.Produce, Aisle.Bakery, Aisle.Meat, Aisle.Dairy, Aisle.Frozen, Aisle.Pantry, Aisle.Sweets, Aisle.Drinks, Aisle.Baby, Aisle.Care, Aisle.Household, Aisle.Pets, Aisle.Other];

    private static readonly (Aisle Aisle, string Words)[] Table =
    [
        (Aisle.Produce, "apfel aepfel birne banane orange mandarine zitrone limette traube erdbeere himbeere heidelbeere beere kirsche pfirsich nektarine melone ananas mango kiwi avocado tomate gurke paprika salat karotte moehre zwiebel knoblauch kartoffel zucchini aubergine brokkoli blumenkohl kohl kohlrabi spinat lauch porree sellerie fenchel spargel kuerbis pilz champignon radieschen rucola basilikum petersilie schnittlauch kraeuter ingwer obst gemuese apple pear lemon lime grape berry strawberry tomato cucumber pepper lettuce carrot onion garlic potato broccoli cabbage spinach mushroom herbs fruit vegetable"),
        (Aisle.Bakery, "brot broetchen toast baguette brezel croissant semmel laugenstange knaeckebrot wrap tortilla fladenbrot kuchen bread roll bun bagel cake"),
        (Aisle.Dairy, "milch butter margarine kaese quark joghurt sahne schmand frischkaese mozzarella parmesan feta gouda ei eier skyr kefir buttermilch pudding hafermilch sojamilch mandelmilch milk cheese yogurt yoghurt cream egg eggs"),
        (Aisle.Meat, "fleisch hackfleisch haehnchen huhn pute rind schwein schnitzel steak wurst salami schinken speck bacon wiener bratwurst leberwurst aufschnitt lachs fisch thunfischsteak garnele tofu meat beef pork chicken turkey ham sausage fish salmon shrimp"),
        (Aisle.Frozen, "tiefkuehl tk pizza fischstaebchen pommes eis speiseeis eiswuerfel tiefkuehlgemuese frozen fries icecream"),
        (Aisle.Pantry, "nudel spaghetti penne pasta reis mehl zucker salz pfeffer oel olivenoel essig senf ketchup mayonnaise sosse sauce tomatenmark passierte dose linsen bohnen kichererbsen mais erbsen thunfisch kokosmilch bruehe gewuerz backpulver hefe vanillezucker haferflocken muesli cornflakes honig marmelade nutella nuss mandel walnuss couscous bulgur flour sugar salt rice noodle oil vinegar mustard beans lentils chickpeas corn cereal oats honey jam nuts stock spice"),
        (Aisle.Sweets, "schokolade keks gummibaerchen bonbon chips salzstangen riegel popcorn suessigkeit cracker chocolate cookie candy crisps snack"),
        (Aisle.Drinks, "wasser sprudel saft apfelsaft orangensaft cola limo limonade bier wein sekt kaffee tee kakao eistee water juice soda beer wine coffee tea"),
        (Aisle.Household, "klopapier toilettenpapier kuechenrolle taschentuch taschentuecher spuelmittel spueltabs waschmittel weichspueler muellbeutel alufolie backpapier frischhaltefolie schwamm reiniger batterie batterien gluehbirne kerze serviette dishwasher detergent foil sponge battery bulb"),
        (Aisle.Care, "shampoo duschgel seife zahnpasta zahnbuerste deo creme sonnencreme rasierer tampon binde pflaster wattestaebchen haargel soap toothpaste toothbrush deodorant razor plaster lotion"),
        (Aisle.Baby, "windel windeln feuchttuecher babybrei milchpulver schnuller diaper diapers wipes formula"),
        (Aisle.Pets, "hundefutter katzenfutter katzenstreu futter leckerli vogelfutter petfood litter"),
    ];

    private static readonly (string Word, Aisle Aisle)[] Words = [.. Table
        .SelectMany(t => t.Words.Split(' ').Select(w => (Word: w, t.Aisle)))
        .OrderByDescending(w => w.Word.Length).ThenBy(w => w.Word, StringComparer.Ordinal)];

    /// <summary>The group of an entry; <see cref="Aisle.Other"/> when no word is known.</summary>
    public static Aisle Of(string? text)
    {
        var tokens = Tokens(text);
        var best = (Length: 0, Aisle: Aisle.Other);
        foreach (var token in tokens)
        {
            foreach (var (word, aisle) in Words)
            {
                if (word.Length <= best.Length)
                {
                    break;
                }

                if (Matches(token, word))
                {
                    best = (word.Length, aisle);
                    break;
                }
            }
        }

        return best.Aisle;
    }

    /// <summary>The word itself, its plural, or a compound that ends with it (only words of four letters and more: "eis" is not the end of "Reis").</summary>
    private static bool Matches(string token, string word)
    {
        if (token == word)
        {
            return true;
        }

        if (word.Length < 4)
        {
            return false;
        }

        foreach (var end in (ReadOnlySpan<string>)["", "n", "en", "e", "er", "s", "es"])
        {
            if (token.EndsWith(word + end, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static List<string> Tokens(string? text)
    {
        var list = new List<string>();
        var word = new StringBuilder();
        foreach (var c in (text ?? string.Empty).ToLower(CultureInfo.InvariantCulture))
        {
            if (char.IsLetter(c))
            {
                word.Append(c switch { 'ä' => "ae", 'ö' => "oe", 'ü' => "ue", 'ß' => "ss", 'é' or 'è' => "e", _ => c.ToString() });
            }
            else if (word.Length > 0)
            {
                list.Add(word.ToString());
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            list.Add(word.ToString());
        }

        return list;
    }
}
