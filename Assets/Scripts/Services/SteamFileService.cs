#if STEAM
using Steamworks;
#endif
using System.Text;
using UnityEngine;

public class SteamFileService : FileService
{
#if STEAM
    public override string Read(string key)
    {
        if (SteamReady())
        {
            if (SteamRemoteStorage.FileExists(key))
            {
                var bytes = new byte[SteamRemoteStorage.GetFileSize(key)];
                SteamRemoteStorage.FileRead(key, bytes, bytes.Length);
                return Encoding.Unicode.GetString(bytes);
            }
            else
            {                
                return null;
            }
        }
        else
        {
            return base.Read(key);
        }
    }

    public override void Write(string key, string value)
    {
        var success = false;
        if (SteamReady())
        {
            var bytes = Encoding.Unicode.GetBytes(value);

            ulong totalBytes;
            ulong availableBytes;
            if (SteamRemoteStorage.GetQuota(out totalBytes, out availableBytes))
            {
                //Debug.Log("Total Bytes: " + totalBytes);
                //Debug.Log("Available Bytes: " + availableBytes);
            }

            //Debug.Log("SteamRemoteStorage.FileWrite(" + key + ", bytes, " + bytes.Length + ")");
            success = SteamRemoteStorage.FileWrite(key, bytes, bytes.Length);
            if (!success)
            {
                Debug.Log("Total Bytes: " + totalBytes);
                Debug.Log("Available Bytes: " + availableBytes);
                Debug.Log("SteamRemoteStorage.FileWrite(" + key + ", bytes, " + bytes.Length + ")");
                Debug.LogError("SteamRemoteStorage.FileWrite failed");
            }
        }

        //I think this should always happen. It didn't in Epic 2. Not sure why. It'd be the backup that Read would access if steam wasn't ready.
        //if (!success)
        {
            base.Write(key, value);
        }
    }

    public override void Delete(string key)
    {
        if (SteamReady())
        {
            SteamRemoteStorage.FileDelete(key);
        }
        base.Delete(key);
    }

    public bool SteamReady()
    {
        if (!SteamManager.Initialized)
        {
            Debug.LogError("SteamManager is Not Initialized");
            return false;
        }

        if (!SteamRemoteStorage.IsCloudEnabledForApp())
        {
            Debug.LogWarning("Cloud Storage Not Enabled For App");
            return false;
        }

        if (!SteamRemoteStorage.IsCloudEnabledForAccount())
        {
            Debug.LogWarning("Cloud Storage Not Enabled For Account");
            return false;
        }

        return true;
    }
#endif
}
