using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using System.Net.Mail;

namespace Core.Common.Extension;

public static class StringExtensions
{
    public static string ConvertDateFormatMMYY(this string inputDate)
    {
        // Parse the inputDate using the original format
        var date = DateTime.ParseExact(inputDate, "MM/yy", null);

        // Format the date using the desired format
        var outputDate = date.ToString("yy/MM");

        return outputDate.Replace("/", "");
    }

    public static T Deserialize<T>(this string data)
    {
        T? result = JsonSerializer.Deserialize<T>(data);
        if (result == null)
            throw new InvalidOperationException("Deserialization returned null.");
        return result;
    }

    public static T CaseInsensitiveDeserialize<T>(this string data)
    {
        T? result = JsonSerializer.Deserialize<T>(
            data,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                Converters = { new JsonStringEnumConverter() }
            }
        );
        if (result == null)
            throw new InvalidOperationException("Deserialization returned null.");
        return result;
    }

    public static string AsNigerianNumber(this string phoneNumber)
    {
        const string countryCode = "234";

        phoneNumber = phoneNumber.Replace("+", "");

        var index = phoneNumber.IndexOf(countryCode, StringComparison.Ordinal);

        if (index == 0)
            phoneNumber = phoneNumber.Remove(index, countryCode.Length);

        return !phoneNumber.StartsWith("0") ? $"0{phoneNumber}" : phoneNumber;
    }

    public static bool IsValidNigerianNumber(this string number)
    {
        // Basic validation for Nigerian phone numbers
        if (string.IsNullOrWhiteSpace(number)) return false;

        // Remove any whitespace
        number = number.Trim();

        // Check different valid formats
        if (number.StartsWith("+234"))
        {
            // International format: +2347017775957 (14 characters)
            if (number.Length != 14) return false;
            return number.Substring(1).All(char.IsDigit); // Skip the '+' sign
        }
        else if (number.StartsWith("234"))
        {
            // Country code format: 2347017775957 (13 characters)
            if (number.Length != 13) return false;
            return number.All(char.IsDigit);
        }
        else if (number.StartsWith("0"))
        {
            // Local format: 07017775957 (11 characters)
            if (number.Length != 11) return false;
            return number.All(char.IsDigit);
        }

        return false;
    }

    public static bool IsValidEmail(this string email)
    {
        try
        {
            _ = new MailAddress(email);
            return true;

        }
        catch
        {
            return false;
        }
    }





    public static string GetFileName(this IFormFile file)
    {
        var fileName = new string(
            Path.GetFileNameWithoutExtension(file.FileName).Take(10).ToArray()
        ).Replace(' ', '-');

        return fileName
            + DateTime.Now.ToString("yyMMddhhmmssfff")
            + Path.GetExtension(file.FileName);
    }

    public static string GetContentType(this string path)
    {
        Dictionary<string, string> types = GetMimeTypes();
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return types.TryGetValue(ext, out var contentType) ? contentType : "application/octet-stream";
    }



    private static Dictionary<string, string> GetMimeTypes()
    {
        return new Dictionary<string, string>
        {
            { ".txt", "text/plain" },
            { ".pdf", "application/pdf" },
            { ".doc", "application/vnd.ms-word" },
            { ".docx", "application/vnd.ms-word" },
            { ".xls", "application/vnd.ms-excel" },
            { ".xlsx", "application/vnd.openxmlformatsofficedocument.spreadsheetml.sheet" },
            { ".png", "image/png" },
            { ".jpg", "image/jpeg" },
            { ".jpeg", "image/jpeg" },
            { ".gif", "image/gif" },
            { ".csv", "text/csv" }
        };
    }


    public static string ToSnakeCase(this string text)
    {
        if (string.IsNullOrEmpty(text)) return text;

        var builder = new StringBuilder(text.Length + Math.Min(2, text.Length / 5));
        var previousCategory = default(char);

        for (var currentIndex = 0; currentIndex < text.Length; currentIndex++)
        {
            var currentChar = text[currentIndex];
            if (currentChar == '_')
            {
                builder.Append('_');
                previousCategory = '_';
            }
            else if (char.IsUpper(currentChar))
            {
                if (previousCategory != '_' && previousCategory != default && !char.IsUpper(previousCategory))
                    builder.Append('_');
                builder.Append(char.ToLower(currentChar));
                previousCategory = currentChar;
            }
            else
            {
                builder.Append(currentChar);
                previousCategory = currentChar;
            }
        }

        return builder.ToString();
    }


}
