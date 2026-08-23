using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using GambaWhere.Services;

namespace GambaWhere.UI.CardEffects;

/// <summary>Central dispatcher for all card effect draw calls.</summary>
public static class CardEffectDrawer
{
    public static void DrawFill(ImDrawListPtr dl, CardEffectType effect, Vector2 min, Vector2 max, double time, uint seed, ImageService images)
    {
        switch (effect)
        {
            case CardEffectType.Booster:
                BoosterCardEffect.DrawHolographicFill(dl, min, max, time, seed);
                break;
            case CardEffectType.Beta:
                BetaCardEffect.DrawLightningFill(dl, min, max, time, seed);
                break;
            case CardEffectType.Hearts:
                HeartsCardEffect.DrawHeartsFill(dl, min, max, time, seed);
                break;
            case CardEffectType.HighRoller:
                HighRollerCardEffect.DrawHighRollerFill(dl, min, max, time, seed);
                break;
            case CardEffectType.Galaxy:
                GalaxyCardEffect.DrawGalaxyFill(dl, min, max, time, seed, images);
                break;
        }
    }

    public static void DrawFoil(ImDrawListPtr dl, CardEffectType effect, Vector2 min, Vector2 max, double time, ImageService images)
    {
        switch (effect)
        {
            case CardEffectType.Booster:
                BoosterCardEffect.DrawHolographicFoil(dl, min, max, time);
                break;
            case CardEffectType.Beta:
                BetaCardEffect.DrawLightningFoil(dl, min, max, time);
                break;
            case CardEffectType.Hearts:
                HeartsCardEffect.DrawHeartsFoil(dl, min, max, time);
                break;
            case CardEffectType.HighRoller:
                HighRollerCardEffect.DrawHighRollerFoil(dl, min, max, time);
                break;
            case CardEffectType.Galaxy:
                GalaxyCardEffect.DrawGalaxyFoil(dl, min, max, time, images);
                break;
        }
    }

    public static void DrawBorder(ImDrawListPtr dl, CardEffectType effect, Vector2 min, Vector2 max, float rounding, double time)
    {
        switch (effect)
        {
            case CardEffectType.Booster:
                BoosterCardEffect.DrawHolographicBorder(dl, min, max, rounding, time);
                break;
            case CardEffectType.Beta:
                BetaCardEffect.DrawLightningBorder(dl, min, max, rounding, time);
                break;
            case CardEffectType.Hearts:
                HeartsCardEffect.DrawHeartsBorder(dl, min, max, rounding, time);
                break;
            case CardEffectType.Galaxy:
                GalaxyCardEffect.DrawGalaxyBorder(dl, min, max, rounding, time);
                break;
        }
    }

    public static bool HasCustomBorder(CardEffectType effect) => effect switch
    {
        CardEffectType.Booster or CardEffectType.Beta or CardEffectType.Hearts or CardEffectType.Galaxy => true,
        _ => false,
    };

    public static void DrawBorderAfterChildWindow(CardEffectType effect, Vector2 min, Vector2 max, float rounding, double time)
    {
        if (!HasCustomBorder(effect)) return;
        var dl = ImGui.GetWindowDrawList();
        var bleed = 10f * ImGuiHelpers.GlobalScale;
        var edge = 5f * ImGuiHelpers.GlobalScale;
        var wMin = ImGui.GetWindowPos() - new Vector2(edge, edge);
        var wMax = wMin + ImGui.GetWindowSize() + new Vector2(edge * 2f, edge * 2f);
        dl.PushClipRect(
            Vector2.Max(min - new Vector2(bleed, bleed), wMin),
            Vector2.Min(max + new Vector2(bleed, bleed), wMax),
            false);
        DrawBorder(dl, effect, min, max, rounding, time);
        dl.PopClipRect();
    }
}
