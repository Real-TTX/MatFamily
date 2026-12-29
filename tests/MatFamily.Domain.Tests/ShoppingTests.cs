using System.Globalization;

namespace MatFamily.Domain.Tests;

public sealed class ShoppingTests
{
    [Theory]
    [InlineData("2 l Milch", Aisle.Dairy)]
    [InlineData("Kokosmilch", Aisle.Pantry)]
    [InlineData("Äpfel", Aisle.Produce)]
    [InlineData("Vollkornbrot", Aisle.Bakery)]
    [InlineData("Brötchen", Aisle.Bakery)]
    [InlineData("Reis", Aisle.Pantry)]
    [InlineData("Eis", Aisle.Frozen)]
    [InlineData("Eier", Aisle.Dairy)]
    [InlineData("Klopapier", Aisle.Household)]
    [InlineData("Olivenöl", Aisle.Pantry)]
    [InlineData("Windeln Größe 4", Aisle.Baby)]
    [InlineData("Katzenfutter", Aisle.Pets)]
    [InlineData("Orangensaft", Aisle.Drinks)]
    [InlineData("tomatoes", Aisle.Produce)]
    [InlineData("Geschenk für Oma", Aisle.Other)]
    [InlineData("", Aisle.Other)]
    [InlineData(null, Aisle.Other)]
    public void A_word_finds_its_aisle(string? text, Aisle expected) => Assert.Equal(expected, Aisles.Of(text));

    [Fact]
    public void Every_aisle_has_a_place_in_the_order() => Assert.Equal(Enum.GetValues<Aisle>().Order(), Aisles.InOrder.Order());

    [Theory]
    [InlineData("500 g Mehl", "500 g", "Mehl")]
    [InlineData("500g Mehl", "500 g", "Mehl")]
    [InlineData("1,5 kg Kartoffeln", "1,5 kg", "Kartoffeln")]
    [InlineData("1/2 TL Salz", "0,5 TL", "Salz")]
    [InlineData("1 ½ Zwiebeln", "1,5", "Zwiebeln")]
    [InlineData("1 1/2 Zwiebeln", "1,5", "Zwiebeln")]
    [InlineData("½ Bund Petersilie", "0,5 Bund", "Petersilie")]
    [InlineData("2 x Joghurt", "2", "Joghurt")]
    [InlineData("3 Eier", "3", "Eier")]
    [InlineData("1 Pck. Backpulver", "1 Pck.", "Backpulver")]
    [InlineData("etwas Salz", "", "etwas Salz")]
    [InlineData("500 g", "500", "g")]
    [InlineData("7up", "7", "up")]
    [InlineData("3", "", "3")]
    [InlineData("1/0 Eier", "", "1/0 Eier")]
    public void A_line_is_read(string line, string quantity, string name)
    {
        var amount = Amounts.Read(line);
        Assert.Equal((quantity, name), (amount.Quantity(CultureInfo.GetCultureInfo("de-DE")), amount.Name));
    }

    [Fact]
    public void Servings_scale_the_numbers_only()
    {
        Assert.Equal(300, Amounts.Scale(Amounts.Read("200 g Reis"), 4, 6).Value);
        Assert.Null(Amounts.Scale(Amounts.Read("etwas Salz"), 4, 6).Value);
        Assert.Equal(200, Amounts.Scale(Amounts.Read("200 g Reis"), 0, 6).Value);
    }

    [Fact]
    public void The_same_thing_in_the_same_unit_adds_up()
    {
        var sum = Amounts.Sum(new[] { "200 g Mehl", "3 Eier", "300 g mehl", "1 Dose Mehl", "Salz", "Salz" }.Select(Amounts.Read));
        Assert.Equal(["500 g Mehl", "3 Eier", "1 Dose Mehl", "Salz"], sum.Select(a => (a.Quantity(CultureInfo.InvariantCulture) + " " + a.Name).Trim()));
    }

    [Theory]
    [InlineData("500 ml Milch", "500 ml Milch", "1 l")]
    [InlineData("1 l Milch", "250 ml Milch", "1.25 l")]
    [InlineData("200 g Mehl", "0,3 kg mehl", "500 g")]
    [InlineData("1 kg Mehl", "1 kg Mehl", "2 kg")]
    [InlineData("2 cl Rum", "4 cl Rum", "60 ml")]
    [InlineData("2 Eier", "3 Eier", "5")]
    public void Weights_and_volumes_add_up_across_their_units(string one, string other, string sum)
    {
        var (a, b) = (Amounts.Read(one), Amounts.Read(other));
        Assert.True(Amounts.CanAdd(a, b));
        Assert.Equal(sum, Amounts.Add(a, b).Quantity(CultureInfo.InvariantCulture));
    }
}
