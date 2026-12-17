using VK.Blocks.AI.Psyche;

namespace VK.Blocks.AI.Cortex.Situation.Internal;

// [AP.03] Internal constants in internal namespace, mirroring ProfileConstants
internal static class SituationConstants
{
    public static class XmlTags
    {
        public const string SituationalPresence = "situational_presence";
        public const string Temporal = "temporal";
        public const string Client = "client";
        public const string Environment = "environment";
    }

    public static class Defaults
    {
        public const int BusinessHoursStartHour = 9;
        public const int BusinessHoursEndHour = 18;
        public const VKPromptRelativeDepth RelativeDepth = VKPromptRelativeDepth.AfterPersona;
        public const int DepthPriority = 100;
        public const string TagName = XmlTags.SituationalPresence;
    }
}
