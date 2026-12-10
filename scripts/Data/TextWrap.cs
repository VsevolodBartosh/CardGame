using System.Collections.Generic;
using System.Text;

namespace CardGame;

/// <summary>Перенос текста по количеству символов в строке (лимиты — в TextLimits).</summary>
public static class TextWrap
{
	/// <summary>
	/// Разбить текст на строки не длиннее maxChars символов. Переносим по пробелам,
	/// уже существующие переносы строк (\n) сохраняются.
	/// Пример: Wrap("Барон Суббота", 6) → "Барон\nСуббот\nа" (слово длиннее строки режется).
	/// </summary>
	public static string Wrap(string text, int maxChars)
	{
		if (string.IsNullOrEmpty(text) || maxChars < 1)
			return text;

		var lines = new List<string>();
		foreach (string paragraph in text.Split('\n'))
			WrapParagraph(paragraph, maxChars, lines);
		return string.Join("\n", lines);
	}

	private static void WrapParagraph(string paragraph, int maxChars, List<string> lines)
	{
		var line = new StringBuilder();
		foreach (string word in paragraph.Split(' '))
		{
			string rest = word;

			// Слово не влезает даже в пустую строку — режем его на куски по maxChars.
			while (rest.Length > maxChars)
			{
				if (line.Length > 0)
				{
					lines.Add(line.ToString());
					line.Clear();
				}
				lines.Add(rest[..maxChars]);
				rest = rest[maxChars..];
			}

			// +1 — пробел между словами.
			int lengthWithWord = line.Length == 0 ? rest.Length : line.Length + 1 + rest.Length;
			if (lengthWithWord > maxChars)
			{
				lines.Add(line.ToString());
				line.Clear();
			}

			if (line.Length > 0)
				line.Append(' ');
			line.Append(rest);
		}
		lines.Add(line.ToString());
	}
}
