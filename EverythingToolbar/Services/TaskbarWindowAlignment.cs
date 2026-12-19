using System;
using System.Collections.Generic;
using Res = EverythingToolbar.Properties.Resources;

namespace EverythingToolbar.Services
{
    public enum TaskbarWindowAlignment
    {
        Left,
        LeftOfIcons,
        RightOfIcons,
        Right,
    }

    public static class TaskbarWindowAlignmentHelper
    {
        public static TaskbarWindowAlignment ResolveEffectiveAlignment(string? value, bool isTaskbarCenterAligned)
        {
            TaskbarWindowAlignment alignment = Enum.TryParse(value, out TaskbarWindowAlignment parsed)
                ? parsed
                : TaskbarWindowAlignment.Right;

            if (!isTaskbarCenterAligned)
            {
                return alignment switch
                {
                    TaskbarWindowAlignment.LeftOfIcons => TaskbarWindowAlignment.RightOfIcons,
                    TaskbarWindowAlignment.Left => TaskbarWindowAlignment.Right,
                    _ => alignment,
                };
            }

            return alignment;
        }

        public static List<KeyValuePair<string, string>> GetAvailableOptions(bool isTaskbarCenterAligned)
        {
            if (isTaskbarCenterAligned)
            {
                return
                [
                    new(Res.SettingsTaskbarWindowAlignmentLeft, nameof(TaskbarWindowAlignment.Left)),
                    new(Res.SettingsTaskbarWindowAlignmentLeftOfIcons, nameof(TaskbarWindowAlignment.LeftOfIcons)),
                    new(Res.SettingsTaskbarWindowAlignmentRightOfIcons, nameof(TaskbarWindowAlignment.RightOfIcons)),
                    new(Res.SettingsTaskbarWindowAlignmentRight, nameof(TaskbarWindowAlignment.Right)),
                ];
            }

            return
            [
                new(Res.SettingsTaskbarWindowAlignmentRightOfIcons, nameof(TaskbarWindowAlignment.RightOfIcons)),
                new(Res.SettingsTaskbarWindowAlignmentRight, nameof(TaskbarWindowAlignment.Right)),
            ];
        }
    }
}
