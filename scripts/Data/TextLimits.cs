namespace CardGame;

/// <summary>
/// Все настройки «сколько текста помещается» в одном месте.
///
/// MaxChars… — сколько символов максимум в одной строке поля. Длиннее — текст переносится
/// на следующую строку по словам (см. TextWrap). Слово длиннее строки режется посередине.
/// Меняйте числа здесь, остальной код трогать не нужно.
///
/// MaxHeight… / …Rows — сколько места поле занимает на экране. Всё, что не влезло, прокручивается
/// (колёсиком мыши, полосой прокрутки или пальцем на телефоне).
/// </summary>
public static class TextLimits
{
	// ───────── Окно подробностей карты ─────────

	/// <summary>Название карты (крупный шрифт).</summary>
	public const int MaxCharsDetailsName = 22;

	/// <summary>Поле с типами и тэгами («Существо, Герой — Демон»).</summary>
	public const int MaxCharsDetailsTypes = 24;

	/// <summary>Поле с мана-стоимостью («Цена: 2 Золото или 1 Вера»).</summary>
	public const int MaxCharsDetailsManaCost = 14;

	/// <summary>Описание способностей.</summary>
	public const int MaxCharsDetailsDescription = 38;

	/// <summary>Меню пояснений к эффектам и ключевым словам (правая панель).</summary>
	public const int MaxCharsGlossary = 34;

	/// <summary>Высота описания в пикселях: длиннее — прокрутка.</summary>
	public const float MaxHeightDetailsDescription = 240f;

	/// <summary>Высота меню пояснений в пикселях: длиннее — прокрутка.</summary>
	public const float MaxHeightGlossary = 380f;

	// ───────── Драфт ─────────

	/// <summary>Название под картой на выбор.</summary>
	public const int MaxCharsDraftCardName = 14;

	/// <summary>Название под героем в левой колонке.</summary>
	public const int MaxCharsDraftHeroName = 12;

	// ───────── Окно колоды / сброса (и колоды в драфте) ─────────

	/// <summary>Сколько рядов карт видно сразу. Остальные — прокруткой.</summary>
	public const int DeckViewRows = 3;

	/// <summary>Сколько карт в одном ряду.</summary>
	public const int DeckViewColumns = 7;
}
