using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>機器・部品の区分。</summary>
    public enum PartCategory
    {
        [Description("制御盤")] Panel,
        [Description("中継盤")] RelayBox,
        [Description("リモート機器")] Remote,
        [Description("センサー")] Sensor,
        [Description("モーター")] Motor,
        [Description("アクチュエーター")] Actuator,
        [Description("安全ドアスイッチ")] DoorSwitch,
        [Description("電磁ロック")] DoorLock,
        [Description("ライトカーテン")] LightCurtain,
        [Description("表示灯")] SignalLight,
        [Description("ブザー")] Buzzer,
        [Description("分岐コネクタ")] Branch,
        [Description("中継コネクタ")] RelayConnector,
        [Description("中継ケーブル")] RelayCable,
        [Description("その他")] Other
    }

    /// <summary>端末の種類。</summary>
    public enum TerminationKind
    {
        [Description("コネクタ")] Connector,
        [Description("バラ線")] LooseWire,
        [Description("端子台")] Terminal
    }

    /// <summary>コネクタの外形。</summary>
    public enum ConnectorShape
    {
        [Description("-")] None,
        [Description("M8")] M8,
        [Description("M12")] M12,
        [Description("丸形メタル")] MetalCircular,
        [Description("角形")] Rectangular,
        [Description("D-sub")] DSub,
        [Description("RJ45")] Rj45,
        [Description("DIN(バルブ)")] DinValve,
        [Description("7/8インチ")] Inch78
    }

    public enum ConnectorGender
    {
        [Description("-")] None,
        [Description("オス")] Male,
        [Description("メス")] Female
    }

    public enum PortSide
    {
        [Description("左")] Left,
        [Description("右")] Right
    }

    public enum ProcurementStatus
    {
        [Description("未手配")] NotOrdered,
        [Description("見積中")] Quoting,
        [Description("手配済")] Ordered,
        [Description("一部入荷")] PartiallyReceived,
        [Description("入荷済")] Received,
        [Description("在庫・支給")] Stock
    }

    /// <summary>判定レベル。値が大きいほど重い。</summary>
    public enum IssueLevel
    {
        [Description("OK")] Ok = 0,
        [Description("注意")] Warning = 1,
        [Description("NG")] Error = 2
    }

    /// <summary>列挙値と日本語表記の相互変換。</summary>
    public static class EnumText
    {
        private static readonly Dictionary<Enum, string> Cache = new Dictionary<Enum, string>();

        public static string Of(Enum value)
        {
            lock (Cache)
            {
                string text;
                if (Cache.TryGetValue(value, out text)) return text;
                var field = value.GetType().GetField(value.ToString());
                var attribute = field == null
                    ? null
                    : (DescriptionAttribute)Attribute.GetCustomAttribute(field, typeof(DescriptionAttribute));
                text = attribute == null ? value.ToString() : attribute.Description;
                Cache[value] = text;
                return text;
            }
        }

        public static T[] Values<T>() where T : struct
        {
            return (T[])Enum.GetValues(typeof(T));
        }

        public static string[] Texts<T>() where T : struct
        {
            return Values<T>().Select(v => Of((Enum)(object)v)).ToArray();
        }

        public static T Parse<T>(string text) where T : struct
        {
            foreach (var value in Values<T>())
            {
                if (Of((Enum)(object)value) == text) return value;
            }
            return default(T);
        }
    }
}
