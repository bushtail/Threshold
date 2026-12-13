using System.Globalization;
using System.Text;
namespace Threshold.Core.Amplifier;

public static class PresetNameNormalizer
{
    public static string Normalize(string presetName, int characterLimit)
    {
        ArgumentNullException.ThrowIfNull(presetName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(characterLimit);

        var decomposed = presetName.Normalize(NormalizationForm.FormKD);
        var transliterated = new StringBuilder();

        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            transliterated.Append(Transliterate(character));
        }

        var text = transliterated.ToString();
        var useUppercase = !text.Any(char.IsLower);

        if (useUppercase)
        {
            text = text.ToUpperInvariant();
        }

        var ASCII = new StringBuilder();

        foreach (var character in text)
        {
            if (character >= 32 && character <= 127)
            {
                ASCII.Append(character);
            }
        }

        var result = ASCII.ToString().Trim();

        if (result.Length == 0)
        {
            return "???";
        }

        return result.Length > characterLimit ? result[..characterLimit] : result;
    }

    private static string Transliterate(char character)
    {
        return character switch
        {
            'Ł' => "L",
            'ł' => "l",
            'Œ' => "OE",
            'œ' => "oe",
            'ß' => "ss",
            'Æ' => "AE",
            'æ' => "ae",
            'Ø' => "O",
            'ø' => "o",
            'Ð' => "D",
            'ð' => "d",
            'Þ' => "P",
            'þ' => "p",
            'А' => "A",
            'а' => "a",
            'Б' => "B",
            'б' => "b",
            'В' => "V",
            'в' => "v",
            'Г' => "G",
            'г' => "g",
            'Д' => "D",
            'д' => "d",
            'Е' => "E",
            'е' => "e",
            'Ё' => "E",
            'ё' => "e",
            'Ж' => "Zh",
            'ж' => "zh",
            'З' => "Z",
            'з' => "z",
            'И' => "I",
            'и' => "i",
            'Й' => "Y",
            'й' => "y",
            'К' => "K",
            'к' => "k",
            'Л' => "L",
            'л' => "l",
            'М' => "M",
            'м' => "m",
            'Н' => "N",
            'н' => "n",
            'О' => "O",
            'о' => "o",
            'П' => "P",
            'п' => "p",
            'Р' => "R",
            'р' => "r",
            'С' => "S",
            'с' => "s",
            'Т' => "T",
            'т' => "t",
            'У' => "U",
            'у' => "u",
            'Ф' => "F",
            'ф' => "f",
            'Х' => "Kh",
            'х' => "kh",
            'Ц' => "Ts",
            'ц' => "ts",
            'Ч' => "Ch",
            'ч' => "ch",
            'Ш' => "Sh",
            'ш' => "sh",
            'Щ' => "Shch",
            'щ' => "shch",
            'Ъ' => "\"",
            'ъ' => "\"",
            'Ы' => "Y",
            'ы' => "y",
            'Ь' => "'",
            'ь' => "'",
            'Э' => "E",
            'э' => "e",
            'Ю' => "Yu",
            'ю' => "yu",
            'Я' => "Ya",
            'я' => "ya",
            _ => character.ToString()
        };
    }
}
