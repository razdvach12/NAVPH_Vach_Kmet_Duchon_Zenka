using UnityEngine;
 
// Associates a string track identifier with an AudioClip inside MusicLibrary.
[System.Serializable]
public struct MusicTrack
{
    public string trackName;
    public AudioClip clip;
}
 
// Lookup table of named music tracks and sound-effect clips used by MusicManager.
public class MusicLibrary : MonoBehaviour
{
    public MusicTrack[] tracks;
 
    // Returns the AudioClip registered under trackName, or null if not found.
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