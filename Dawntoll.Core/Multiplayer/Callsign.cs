namespace Dawntoll.Core.Multiplayer;

public sealed record Callsign(int Id, string Name, string Dative, string Genitive)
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
        new(1, "Шпала", "Шпале", "Шпалы"),
        new(2, "Тамбур", "Тамбуру", "Тамбура"),
        new(3, "Гудок", "Гудку", "Гудка"),
        new(4, "Стрелка", "Стрелке", "Стрелки"),
        new(5, "Домкрат", "Домкрату", "Домкрата"),
        new(6, "Рельса", "Рельсе", "Рельсы"),
        new(7, "Свисток", "Свистку", "Свистка"),
        new(8, "Тепловоз", "Тепловозу", "Тепловоза"),
        new(9, "Рассвет", "Рассвету", "Рассвета"),
        new(10, "Зарница", "Зарнице", "Зарницы"),
        new(11, "Филин", "Филину", "Филина"),
        new(12, "Туман", "Туману", "Тумана"),
        new(13, "Уголёк", "Угольку", "Уголька"),
        new(14, "Фитиль", "Фитилю", "Фитиля"),
        new(15, "Кипяток", "Кипятку", "Кипятка"),
        new(16, "Сухарь", "Сухарю", "Сухаря"),
        new(17, "Сахарок", "Сахарку", "Сахарка"),
        new(18, "Семечки", "Семечкам", "Семечек"),
        new(19, "Котелок", "Котелку", "Котелка"),
        new(20, "Термос", "Термосу", "Термоса"),
        new(21, "Баранка", "Баранке", "Баранки"),
        new(22, "Компот", "Компоту", "Компота"),
        new(23, "Безбилетник", "Безбилетнику", "Безбилетника"),
        new(24, "Полундра", "Полундре", "Полундры"),
        new(25, "Сквозняк", "Сквозняку", "Сквозняка"),
        new(26, "Шорох", "Шороху", "Шороха"),
        new(27, "Заноза", "Занозе", "Занозы"),
        new(28, "Зевок", "Зевку", "Зевка"),
        new(29, "Авось", "Авосю", "Авося"),
        new(30, "Крайний", "Крайнему", "Крайнего"),
        new(31, "Зёма", "Зёме", "Зёмы"),
        new(32, "Мабой", "Мабою", "Мабоя"),
        new(33, "Альфредо", "Альфредо", "Альфредо"),
    ];

    public static bool IsValid(int id) => id >= 1 && id <= All.Length;
    public static Callsign Get(int id) => All[id - 1];
    public static Callsign Choose(IEnumerable<int> occupied)
    {
        var available = All.Where(sign => !occupied.Contains(sign.Id)).ToArray();
        return available[Random.Shared.Next(available.Length)];
    }
}
