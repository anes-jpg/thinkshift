using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace ThinkShift.Configuration;

/// <summary>
/// Handles persistence of <see cref="UserProfile"/> to <c>appsettings.json</c>.
/// Provides save, load, and reset operations with robust error handling.
/// </summary>
public static class UserProfileService
{
    private const string FileName = "appsettings.json";
    private static readonly string AppDataDirectory;
    private static readonly string ProfilePath;

    static UserProfileService()
    {
        AppDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ThinkShift");

        ProfilePath = Path.Combine(AppDataDirectory, FileName);
    }

    /// <summary>
    /// Loads the user profile from disk. Returns a default profile if no saved
    /// profile exists or if deserialization fails.
    /// </summary>
    public static UserProfile Load()
    {
        try
        {
            if (!File.Exists(ProfilePath))
            {
                Debug.WriteLine($"[UserProfileService] No saved profile found at {ProfilePath}. Using defaults.");
                return new UserProfile();
            }

            var json = File.ReadAllText(ProfilePath);
            var profile = JsonSerializer.Deserialize<UserProfile>(json, UserProfile.JsonOptions);

            if (profile == null)
            {
                Debug.WriteLine("[UserProfileService] Profile deserialized to null. Using defaults.");
                return new UserProfile();
            }

            Debug.WriteLine($"[UserProfileService] Profile loaded: ActiveProfile={profile.ActiveProfileName}, " +
                            $"PL1={profile.CpuPl1Watts}W, PL2={profile.CpuPl2Watts}W, " +
                            $"GPU Core={profile.GpuCoreOffsetMhz}MHz, GPU Mem={profile.GpuMemoryOffsetMhz}MHz");

            return profile;
        }
        catch (JsonException ex)
        {
            Debug.WriteLine($"[UserProfileService] JSON parse error: {ex.Message}. Using defaults.");
            return new UserProfile();
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"[UserProfileService] File read error: {ex.Message}. Using defaults.");
            return new UserProfile();
        }
        catch (UnauthorizedAccessException ex)
        {
            Debug.WriteLine($"[UserProfileService] Access denied reading profile: {ex.Message}. Using defaults.");
            return new UserProfile();
        }
    }

    /// <summary>
    /// Saves the user profile to disk. Creates the directory if it doesn't exist.
    /// </summary>
    public static bool Save(UserProfile profile)
    {
        try
        {
            // Ensure the directory exists
            Directory.CreateDirectory(AppDataDirectory);

            var json = JsonSerializer.Serialize(profile, UserProfile.JsonOptions);
            File.WriteAllText(ProfilePath, json);

            Debug.WriteLine($"[UserProfileService] Profile saved to {ProfilePath}");
            return true;
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"[UserProfileService] File write error: {ex.Message}");
            return false;
        }
        catch (UnauthorizedAccessException ex)
        {
            Debug.WriteLine($"[UserProfileService] Access denied writing profile: {ex.Message}");
            return false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[UserProfileService] Unexpected error saving profile: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Deletes the saved profile and returns a fresh default profile.
    /// </summary>
    public static UserProfile Reset()
    {
        try
        {
            if (File.Exists(ProfilePath))
            {
                File.Delete(ProfilePath);
                Debug.WriteLine("[UserProfileService] Saved profile deleted.");
            }
        }
        catch (IOException ex)
        {
            Debug.WriteLine($"[UserProfileService] Error deleting profile: {ex.Message}");
        }

        return new UserProfile();
    }

    /// <summary>
    /// Returns the full path to the saved profile file.
    /// </summary>
    public static string GetProfilePath() => ProfilePath;
}
