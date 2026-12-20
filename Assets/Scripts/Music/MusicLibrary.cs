using UnityEngine;
 
/// <summary>
/// Associates a string track identifier with an <see cref="AudioClip"/> inside <see cref="MusicLibrary"/>.
/// </summary>
[System.Serializable]
public struct MusicTrack
{
    public string trackName;
    public AudioClip clip;
}
 
/// <summary>
/// Lookup table of named music tracks and sound-effect clips used by <see cref="MusicManager"/>.
/// </summary>
public class MusicLibrary : MonoBehaviour
{
    public MusicTrack[] tracks;
 
    /// <summary>
    /// Returns the <see cref="AudioClip"/> registered under <paramref name="trackName"/>, or <c>null</c> if not found.
    /// </summary>
    public AudioClip GetClipFromName(string trackName)
    {
        foreach (var track in tracks)
        {
            if (track.trackName == trackName)
            {
                return track.clip;
            }
        }
        return null;
    }
}