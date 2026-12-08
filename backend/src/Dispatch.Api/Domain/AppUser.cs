namespace Dispatch.Api.Domain;

/// <summary>A desk user. No passwords: the brief excludes authentication, so a user is picked on the login screen.</summary>
public class AppUser
{
    private AppUser() { }

    public AppUser(string name, UserRole role)
    {
        Name = name;
        Role = role;
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }
}
