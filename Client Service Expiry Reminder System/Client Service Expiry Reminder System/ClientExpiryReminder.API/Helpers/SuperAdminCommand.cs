using System.Text;
using ClientExpiryReminder.API.Services;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// <c>dotnet ClientExpiryReminder.API.dll super-admin</c>: asks for an email address and password, then creates
/// that super admin, or resets the password when the address already has an account. It needs access to the
/// server, so unlike a set-up page on the site nobody else can use it.
/// </summary>
public static class SuperAdminCommand
{
    public const string Name = "super-admin";

    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(IServiceProvider services)
    {
        Console.Write("Email address: ");
        var email = Console.ReadLine() ?? string.Empty;
        var password = ReadPassword("Password (8 to 128 characters, not shown): ");
        if (ReadPassword("Same password again: ") != password)
        {
            Console.WriteLine("The passwords do not match. Nothing was changed.");
            return 1;
        }

        try
        {
            await using var scope = services.CreateAsyncScope();
            var created = await scope.ServiceProvider.GetRequiredService<IUserService>().SetSuperAdminAsync(email, password);
            Console.WriteLine(created ? "Super admin created. You can sign in now." : "Password changed. You can sign in now.");
            return 0;
        }
        catch (BusinessValidationException ex)
        {
            Console.WriteLine($"{string.Join(" ", ex.Errors.Values.SelectMany(e => e))} Nothing was changed.");
            return 1;
        }
    }

    private static string ReadPassword(string prompt)
    {
        Console.Write(prompt);
        if (Console.IsInputRedirected)
            return Console.ReadLine() ?? string.Empty;

        var password = new StringBuilder();
        while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
        {
            if (key.Key == ConsoleKey.Backspace)
                password.Length = Math.Max(0, password.Length - 1);
            else if (!char.IsControl(key.KeyChar))
                password.Append(key.KeyChar);
        }
        Console.WriteLine();
        return password.ToString();
    }
}
