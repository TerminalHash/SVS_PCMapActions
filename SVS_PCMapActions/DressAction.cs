#nullable enable
using System;
using Character;
using SV;
using SV.Chara;

namespace SVS_PCMapActions
{
    /// <summary>
    /// Puts the player character's clothes back on. Undressing in this game is a
    /// per-kind state (ChaFileDefine.ClothesState) on the live HumanCloth plus a
    /// persistent copy in HumanDataStatus.clothesState; both layers are written
    /// so later HighPoly copies come up dressed too. The parts themselves are
    /// never removed, so the current outfit returns unchanged.
    /// </summary>
    internal static class DressAction
    {
        internal static bool IsPlayerNude()
        {
            try
            {
                HumanCloth? cloth = PlayerCloth();
                if (cloth == null) return false;

                // A swimsuit is an outfit, not nudity: cloth parts are hidden
                // while the swimsuit is drawn on the body, so the naked-state
                // test below would misfire in that coordinate type.
                HumanDataStatus? status = cloth.fileStatus;
                if (status != null &&
                    status.coordinateType == (int)ChaFileDefine.CoordinateType.Swimsuit)
                    return false;

                bool anyKind = false;
                foreach (ChaFileDefine.ClothesKind kind in AllKinds)
                {
                    try
                    {
                        // Kinds the current outfit does not have are unrelated.
                        if (!cloth.IsExist(kind)) continue;
                        anyKind = true;
                        // HalfUndress is not full nudity.
                        if (cloth.GetClothesStateType(kind) != ChaFileDefine.ClothesState.Naked) return false;
                    }
                    catch { }
                }
                return anyKind;
            }
            catch { return false; }
        }

        internal static void PutOnClothes()
        {
            try
            {
                HumanCloth? cloth = PlayerCloth();
                if (cloth == null)
                {
                    Plugin.Warn("[Dress] Player clothes are not available.");
                    return;
                }
                if (!IsPlayerNude())
                {
                    MapActionMessage.Show("* You already have clothes on!");
                    return;
                }

                cloth.SetClothesStateAll(ChaFileDefine.ClothesState.Clothing);
                WriteFileState(cloth);
                Plugin.Info("[Dress] Clothes restored.");
            }
            catch (Exception ex)
            {
                Plugin.Warn($"[Dress] Failed: {ex.Message}");
            }
        }

        private static readonly ChaFileDefine.ClothesKind[] AllKinds =
            (ChaFileDefine.ClothesKind[])Enum.GetValues(typeof(ChaFileDefine.ClothesKind));

        private static HumanCloth? PlayerCloth()
        {
            AI? ai = GameChara.PlayerAI;
            return ai?.chaCtrl?.cloth;
        }

        // Persistent per-kind state, same layer SVS_MAHelpers writes so future
        // HighPoly clones and other systems see the PC as dressed.
        private static void WriteFileState(HumanCloth cloth)
        {
            try
            {
                var arr = cloth.fileStatus?.clothesState;
                if (arr == null) return;
                byte v = (byte)ChaFileDefine.ClothesState.Clothing;
                for (int i = 0; i < arr.Length; i++) arr[i] = v;
            }
            catch { }
        }
    }
}
