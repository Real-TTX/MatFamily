using MatFamily.Data;
using MatFamily.Services;

namespace MatFamily.Pages;

/// <summary>Events one below another (<c>_Occurrences</c>); <paramref name="WithDay"/>: the day stands with the time.</summary>
public sealed record OccurrenceList(FamilyContext Family, IReadOnlyList<Occurrence> Items, DateOnly Day, bool WithDay);

/// <summary>An entry of a list with its check (<c>_Item</c>), inside a form that posts to the handler Check of /Lists/View.</summary>
public sealed record ItemRow(FamilyContext Family, ListItem Item, DateOnly Today, bool ShowList, string ReturnUrl);

/// <summary>A post (<c>_Post</c>); <paramref name="Full"/>: with all its comments, on its own page.</summary>
public sealed record PostView(FamilyContext Family, Post Post, string TimeZone, string ReturnUrl, bool Full);

/// <summary>The people to choose from as checks with their pictures (<c>_People</c>).</summary>
public sealed record PeopleChoice(FamilyContext Family, string Name, string Label, IReadOnlyCollection<long> Chosen, string? Hint = null);

/// <summary>A colour to choose (<c>_Colors</c>).</summary>
public sealed record ColorChoice(string Name, string Selected);

/// <summary>What there is to eat (<c>_Meals</c>).</summary>
public sealed record MealRows(IReadOnlyList<Meal> Meals, bool CanEdit);

/// <summary>Ingredients as lines (<c>_Ingredients</c>); <paramref name="CanChoose"/>: with a check for the shopping list.</summary>
public sealed record IngredientRows(IReadOnlyList<string> Lines, IReadOnlyCollection<string> Chosen, bool CanChoose);

/// <summary>The entries of a day of the calendar (<c>_Entries</c>); <paramref name="Large"/>: as high as a finger; <paramref name="Short"/>: when it begins, not until when.</summary>
public sealed record DayEntries(IReadOnlyList<Calendar.CalendarEntry> Items, bool Large, bool Short = false);

/// <summary>Photos to choose (<c>_PhotoField</c>), at most <paramref name="Max"/>.</summary>
public sealed record PhotoChoice(string Label, int Max);
