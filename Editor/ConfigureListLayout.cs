namespace UdonWorks.AvatarPresetUploader
{
    internal static class ConfigureListLayout
    {
        internal const float GroupVerticalInset = 3f;
        internal const float GroupInterItemGap = 3f;

        internal static float OptionHeight(float lineHeight, float spacing, int targetCount, int statusCount, bool expanded)
        {
            float height = lineHeight;
            if (!expanded) return height;
            return height + spacing + (targetCount + statusCount) * (lineHeight + spacing) + lineHeight + spacing;
        }

        internal static float GroupHeight(float lineHeight, float spacing, float optionListHeight, bool expanded)
        {
            float contentHeight = lineHeight;
            if (expanded) contentHeight += spacing + optionListHeight + spacing + lineHeight;
            return contentHeight + GroupVerticalInset * 2f;
        }
    }
}
