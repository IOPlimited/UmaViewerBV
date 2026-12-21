using System;
using UnityEngine;

namespace Gallop
{
    public sealed class LiveStreamingFilterSettingScriptableObject : ScriptableObject
    {
        [Serializable] public class Module { public int Id, AccountType, ViewerCountType; }
        [Serializable] public class Account { public int Id; public Texture Icon; public string Name; }
        public Module[] _moduleSettingDataList;
        public Account[] _accountSettingDataList;
    }
}
