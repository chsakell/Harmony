using System.Text.RegularExpressions;

namespace Harmony.Application.Helpers
{
    /// <summary>
    /// Helper functions for cards
    /// </summary>
    public class CardHelper
    {
        // '.' and ',' are legal in git ref names (feature/HAR-42.fix); ':' is not, so it is left out.
        private static char[] SERIAL_KEY_ALLOWED_NEIGHBOUR_CHARS = [' ', '_', '-', '/', '.', ','];

        public static string DisplayDates(DateTime? startDate, DateTime? dueDate)
        {
            var result = string.Empty;

            if (startDate.HasValue && dueDate.HasValue)
            {
                if (startDate.Value.Month == dueDate.Value.Month)
                {
                    return $"{startDate.Value.ToString("MMM")} {startDate.Value.ToString("dd")} - {dueDate.Value.ToString("dd")}";
                }


                return $"{startDate.Value.ToString("MMM dd")} - {dueDate.Value.ToString("MMM dd")}";
            }
            else if (startDate.HasValue)
            {
                return $"{startDate.Value.ToString("MMM dd")}";
            }
            else if (dueDate.HasValue)
            {
                return $"{dueDate.Value.ToString("MMM dd")}";
            }

            return result;
        }

        /// <summary>
        /// Returns the first card key (for example <c>HAR-42</c>) in the text that has an allowed neighbour
        /// on both sides, or null when there is none or no text.
        /// </summary>
        public static string GetSerialKey(string text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                foreach (Match match in Regex.Matches(text, @"([a-zA-Z]{3,5})-(\d+)", RegexOptions.IgnoreCase))
                {
                    // Check each occurrence at its own position: a repeated key can be valid only later in the text.
                    if (PreviousCharAllowed(text, match.Index) && NextCharAllowed(text, match.Index + match.Length))
                    {
                        return match.Value;
                    }
                }
            }

            return null;
        }

        private static bool PreviousCharAllowed(string text, int keyStart)
        {
            return keyStart == 0 || SERIAL_KEY_ALLOWED_NEIGHBOUR_CHARS.Contains(text[keyStart - 1]);
        }

        private static bool NextCharAllowed(string text, int keyEnd)
        {
            return keyEnd == text.Length || SERIAL_KEY_ALLOWED_NEIGHBOUR_CHARS.Contains(text[keyEnd]);
        }
    }
}
