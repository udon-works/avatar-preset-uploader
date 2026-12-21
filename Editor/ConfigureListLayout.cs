namespace UdonWorks.AvatarPresetUploader
{
    internal static class ConfigureListLayout
    {
        internal const float GroupVerticalInset = 3f;
        internal const float GroupInterItemGap = 3f;

        internal static float OptionHeight(float lineHeight, float spacing, int targetCount,
            System.Collections.Generic.IList<float> noticeHeights, int clearCount, bool expanded)
        {
            float height = lineHeight;
            if (!expanded) return height;
            height += spacing + targetCount * (lineHeight + spacing) + lineHeight + spacing;
            if (noticeHeights == null) return height + clearCount * (lineHeight + spacing);
            for (int i = 0; i < noticeHeights.Count; i++)
                if (noticeHeights[i] > 0f) height += noticeHeights[i] + spacing;
            return height + clearCount * (lineHeight + spacing);
        }

        internal static float TargetNoticeWidth(float optionWidth)
        {
            const float targetIndent = 36f;
            const float removeWidth = 22f;
            const float spacing = 2f;
            return UnityEngine.Mathf.Max(40f, optionWidth - targetIndent - removeWidth - spacing);
        }

        internal static float GroupHeight(float lineHeight, float spacing, float optionListHeight, bool expanded)
        {
            float contentHeight = lineHeight;
            if (expanded) contentHeight += spacing + optionListHeight + spacing + lineHeight;
            return contentHeight + GroupVerticalInset * 2f;
        }
    }
}
