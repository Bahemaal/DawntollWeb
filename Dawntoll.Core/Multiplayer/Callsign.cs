namespace Dawntoll.Core.Multiplayer;

public sealed record Callsign(int Id, string Name, string Dative)
{
    public uint AppearanceSeed { get; } = SeedFromName(Name);

    private static uint SeedFromName(string name)
    {
        var hash = 2166136261u;
        foreach (var letter in name) hash = unchecked((hash ^ letter) * 16777619u);
        return hash;
    }

    private static readonly Callsign[] All =
    [
        new(1, "Шпала", "Шпале"),
        new(2, "Тамбур", "Тамбуру"),
        new(3, "Гудок", "Гудку"),
        new(4, "Стрелка", "Стрелке"),
        new(5, "Домкрат", "Домкрату"),
        new(6, "Рельса", "Рельсе"),
        new(7, "Свисток", "Свистку"),
        new(8, "Тепловоз", "Тепловозу"),
        new(9, "Рассвет", "Рассвету"),
        new(10, "Зарница", "Зарнице"),
        new(11, "Филин", "Филину"),
        new(12, "Туман", "Туману"),
        new(13, "Уголёк", "Угольку"),
        new(14, "Фитиль", "Фитилю"),
        new(15, "Кипяток", "Кипятку"),
        new(16, "Сухарь", "Сухарю"),
        new(17, "Сахарок", "Сахарку"),
        new(18, "Семечки", "Семечкам"),
        new(19, "Котелок", "Котелку"),
        new(20, "Термос", "Термосу"),
        new(21, "Баранка", "Баранке"),
        new(22, "Компот", "Компоту"),
        new(23, "Безбилетник", "Безбилетнику"),
        new(24, "Полундра", "Полундре"),
        new(25, "Сквозняк", "Сквозняку"),
        new(26, "Шорох", "Шороху"),
        new(27, "Заноза", "Занозе"),
        new(28, "Зевок", "Зевку"),
        new(29, "Авось", "Авосю"),
        new(30, "Крайний", "Крайнему"),
        new(31, "Зёма", "Зёме"),
        new(32, "Мабой", "Мабою"),
        new(33, "Альфредо", "Альфредо"),
    ];

    public static bool IsValid(int id) => id >= 1 && id <= All.Length;
    public static Callsign Get(int id) => All[id - 1];
    public static Callsign Choose(IEnumerable<int> occupied)
    {
        var available = All.Where(sign => !occupied.Contains(sign.Id)).ToArray();
        return available[Random.Shared.Next(available.Length)];
    }
}
