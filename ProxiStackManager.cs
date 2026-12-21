using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProxiStack
{
    /// <summary>
    /// ProxiStack-Manager (Stash & Restock) – v3.0 kompatibel.
    /// </summary>
    public static class ProxiStackManager
    {
        public static XUiC_BackpackWindow BackpackWindow { get; private set; }
        public static XUiC_Backpack Backpack { get; private set; }
        public static XUiC_ContainerStandardControls ContainerControls { get; private set; }

        private static float[] lastClickTimes = new float[2];

        public static void InitializeUI(XUiC_BackpackWindow window)
        {
            try
            {
                BackpackWindow = window;
                ContainerControls = window.GetChildByType<XUiC_ContainerStandardControls>();
                Backpack = BackpackWindow?.backpackGrid;
                lastClickTimes[0] = 0f;
                lastClickTimes[1] = 0f;
                Log.Out("[ProxiStack] Stash UI initialized");
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] UI init error: {ex.Message}");
            }
        }

        /// <summary>
        /// Sucht einen Button ausgehend vom Backpack-Fenster (rekursiv) und nur als
        /// Fallback unter <see cref="ContainerControls"/>. Nötig, weil
        /// <c>XUiController.GetChildById</c> ausschließlich den eigenen Teilbaum
        /// durchsucht: seit 1.1.9 hängen btnMoveStash/btnMoveRestock in
        /// <c>rect[@name='header']</c> und damit außerhalb von ContainerStandardControls.
        /// </summary>
        public static XUiController FindButton(string id)
        {
            var root = (XUiController)BackpackWindow;
            if (root != null)
            {
                var found = root.GetChildById(id);
                if (found != null) return found;
            }
            return ContainerControls?.GetChildById(id);
        }

        public static bool HasMoveDestinationOpen(XUiC_BackpackWindow backpackWindow = null)
        {
            try
            {
                XUiC_BackpackWindow window = backpackWindow ?? BackpackWindow;
                if (window == null) return false;

                IInventory moveDestination;
                return window.TryGetMoveDestinationInventory(out moveDestination);
            }
            catch { return false; }
        }

        private static XUiM_LootContainer.EItemMoveKind GetMoveKind(int typeIndex)
        {
            float now = Time.unscaledTime;
            float last = lastClickTimes[typeIndex];
            lastClickTimes[typeIndex] = now;
            return (now - last < 2.0f)
                ? XUiM_LootContainer.EItemMoveKind.FillAndCreate
                : XUiM_LootContainer.EItemMoveKind.FillOnly;
        }

        // ============================================================
        // STASH (EINSORTIEREN)
        // ============================================================
        public static void DoStash()
        {
            try
            {
                if (HasMoveDestinationOpen()) return;

                if (!ConnectionManager.Instance.IsSinglePlayer && !ConnectionManager.Instance.IsServer)
                {
                    var pkg = NetPackageManager.GetPackage<NetPackageProxiStack>()
                        .Setup(GameManager.Instance.World.GetPrimaryPlayerId(), ProxiStackType.Stack);
                    ConnectionManager.Instance.SendToServer(pkg);
                    return;
                }

                PerformStashLocal();
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] DoStash: {ex.Message}");
            }
        }

        public static void PerformStashLocal()
        {
            try
            {
                if (Backpack == null || BackpackWindow == null) return;
                var moveKind = GetMoveKind(0);
                var player = GameManager.Instance.World.GetPrimaryPlayer();
                if (player == null) return;

                var config = ProxiStackMod.Instance.Config;
                var containers = ContainerHelper.FindNearbyContainersStash(
                    new Vector3i(player.position), config.StashDistance, player.entityId);

                foreach (var result in containers)
                {
                    IInventory inv = result.Storage as IInventory;
                    if (inv == null) continue;

                    XUiM_LootContainer.StashItems(
                        BackpackWindow, Backpack, inv,
                        0, ContainerControls?.LockedSlots ?? new PackedBoolArray(0),
                        moveKind, ContainerControls?.MoveStartBottomRight ?? false);
                    result.TileEntity.SetModified();
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] Stash local error: {ex.Message}");
            }
        }

        public static void PerformStashClient(Vector3i center, IEnumerable<Vector3i> offsets)
        {
            try
            {
                if (Backpack == null || HasMoveDestinationOpen()) return;
                var moveKind = GetMoveKind(0);

                foreach (var offset in offsets)
                {
                    var result = ContainerHelper.GetLootableAtPosition(center + offset);
                    if (result.TileEntity == null || result.Storage == null) continue;

                    IInventory inv = result.Storage as IInventory;
                    if (inv == null) continue;

                    XUiM_LootContainer.StashItems(
                        BackpackWindow, Backpack, inv,
                        0, ContainerControls?.LockedSlots ?? new PackedBoolArray(0),
                        moveKind, ContainerControls?.MoveStartBottomRight ?? false);
                    result.TileEntity.SetModified();
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] Stash client error: {ex.Message}");
            }
        }

        // ============================================================
        // RESTOCK (AUFFÜLLEN)
        // ============================================================
        public static void DoRestock()
        {
            try
            {
                if (HasMoveDestinationOpen()) return;

                if (!ConnectionManager.Instance.IsSinglePlayer && !ConnectionManager.Instance.IsServer)
                {
                    var pkg = NetPackageManager.GetPackage<NetPackageProxiStack>()
                        .Setup(GameManager.Instance.World.GetPrimaryPlayerId(), ProxiStackType.Restock);
                    ConnectionManager.Instance.SendToServer(pkg);
                    return;
                }

                PerformRestockLocal();
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] DoRestock: {ex.Message}");
            }
        }

        public static void PerformRestockLocal()
        {
            try
            {
                if (Backpack == null || BackpackWindow == null) return;
                var player = GameManager.Instance.World.GetPrimaryPlayer();
                if (player == null) return;

                var config = ProxiStackMod.Instance.Config;
                var containers = ContainerHelper.FindNearbyContainersStash(
                    new Vector3i(player.position), config.StashDistance, player.entityId);

                foreach (var result in containers)
                {
                    if (FillExistingBackpackStacks(player.bag, result.Items, result.ItemGrid))
                        result.TileEntity.SetModified();
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] Restock local error: {ex.Message}");
            }
        }

        public static void PerformRestockClient(Vector3i center, IEnumerable<Vector3i> offsets)
        {
            try
            {
                if (Backpack == null || HasMoveDestinationOpen()) return;

                var player = GameManager.Instance.World.GetPrimaryPlayer();
                if (player == null) return;

                foreach (var offset in offsets)
                {
                    var result = ContainerHelper.GetLootableAtPosition(center + offset);
                    if (result.TileEntity == null || result.Storage == null) continue;

                    if (FillExistingBackpackStacks(player.bag, result.Items, result.ItemGrid))
                        result.TileEntity.SetModified();
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] Restock client error: {ex.Message}");
            }
        }

        /// <summary>
        /// Füllt ausschließlich bereits vorhandene, kompatible Rucksack-Stacks auf.
        /// Leere Slots werden nie als Ziel verwendet, sodass Restock keine neuen
        /// Stacks und keine zuvor nicht vorhandenen Gegenstände anlegen kann.
        /// Gesperrte Quell-Slots im Behälter werden übersprungen.
        /// </summary>
        private static bool FillExistingBackpackStacks(Bag bag, ItemStack[] sourceStacks, ItemStackGrid sourceGrid = null)
        {
            if (bag == null || sourceStacks == null || sourceStacks.Length == 0)
                return false;

            // v3.3: Bag hat kein GetSlots() mehr — Slot-Array über Bag.ItemGrid.items.
            ItemStack[] targetSlots = ContainerHelper.GetBagItems(bag);
            if (targetSlots == null || targetSlots.Length == 0)
                return false;

            bool sourceModified = false;

            for (int targetIndex = 0; targetIndex < targetSlots.Length; targetIndex++)
            {
                ItemStack targetStack = targetSlots[targetIndex];
                if (targetStack == null || targetStack.IsEmpty() || targetStack.itemValue == null)
                    continue;

                bool targetModified = false;

                for (int sourceIndex = 0; sourceIndex < sourceStacks.Length; sourceIndex++)
                {
                    if (ContainerHelper.IsSlotLocked(sourceGrid, sourceIndex))
                        continue;

                    ItemStack sourceStack = sourceStacks[sourceIndex];
                    if (sourceStack == null || sourceStack.IsEmpty() || sourceStack.itemValue == null)
                        continue;

                    if (!targetStack.itemValue.EqualsForMerging(sourceStack.itemValue))
                        continue;

                    int transferCount = targetStack.StackTransferCount(sourceStack);
                    if (transferCount <= 0)
                        continue;

                    targetStack.count += transferCount;
                    sourceStack.count -= transferCount;

                    if (sourceStack.count <= 0)
                        sourceStacks[sourceIndex] = ItemStack.Empty;

                    targetModified = true;
                    sourceModified = true;
                }

                if (targetModified)
                    bag.SetSlot(targetIndex, targetStack);
            }

            return sourceModified;
        }

        // ============================================================
        // SLOT LOCK
        // ============================================================
        public static bool IsLockHotkeyHeld()
        {
            var config = ProxiStackMod.Instance?.Config;
            if (config == null || !config.EnableForLock) return false;

            KeyCode[] keys = config.LockHotkeys;
            if (keys == null || keys.Length == 0)
                return Input.GetKey(KeyCode.LeftAlt);

            for (int i = 0; i < keys.Length; i++)
            {
                if (!Input.GetKey(keys[i]))
                    return false;
            }
            return true;
        }

        private static void ApplyLockIconColor(XUiController slot, Color32 color)
        {
            var iconSlot = slot?.GetChildById("iconSlotLock")?.ViewComponent as XUiV_Sprite;
            if (iconSlot != null) iconSlot.Color = color;
        }

        private static void ApplyContainerLockUI(XUiController[] slots, XUiC_ContainerStandardControls controls, bool respectHasSlotLocks)
        {
            var config = ProxiStackMod.Instance?.Config;
            if (config == null) return;

            if (slots != null)
            {
                for (int i = 0; i < slots.Length; i++)
                    ApplyLockIconColor(slots[i], config.LockIconColor);
            }

            if (controls != null)
            {
                var lockBtn = controls.GetChildById("btnToggleLockMode")?.ViewComponent;
                if (lockBtn != null)
                {
                    if (!respectHasSlotLocks)
                        lockBtn.IsVisible = config.LockModeIconVisible;
                    else if (!config.LockModeIconVisible)
                        lockBtn.IsVisible = false;
                }
            }
        }

        public static void ToggleSlotLock(XUiC_ItemStack itemStack)
        {
            try
            {
                if (itemStack == null) return;
                if (ContainerControls != null && ContainerControls.UserLockMode) return;

                itemStack.UserLockedSlot = !itemStack.UserLockedSlot;
                BackpackWindow?.UpdateLockedSlots(ContainerControls);

                var config = ProxiStackMod.Instance?.Config;
                if (config != null)
                    ApplyLockIconColor(itemStack, config.LockIconColor);

                itemStack.xui?.PlayMenuClickSound();
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] ToggleSlotLock: {ex.Message}");
            }
        }

        public static void UpdateLockedSlotUI()
        {
            try
            {
                if (Backpack == null) return;
                ApplyContainerLockUI(Backpack.GetItemStackControllers(), ContainerControls, false);
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] UpdateLockedSlotUI: {ex.Message}");
            }
        }

        public static void ToggleLootSlotLock(XUiC_LootWindow window, XUiC_ItemStack itemStack)
        {
            try
            {
                if (window == null || itemStack == null) return;
                if (window.standardControls != null && window.standardControls.UserLockMode) return;

                ItemStackGrid grid = window.te?.ItemGrid;
                if (grid == null || grid.SlotLocks == null) return;
                if (itemStack.SlotNumber < 0 || itemStack.SlotNumber >= grid.Length) return;

                itemStack.UserLockedSlot = !itemStack.UserLockedSlot;
                if (window.standardControls != null)
                {
                    window.UpdateLockedSlots(window.standardControls);
                }
                else
                {
                    grid.SetLocked(itemStack.SlotNumber, itemStack.UserLockedSlot);
                    window.te.SetModified();
                }

                var config = ProxiStackMod.Instance?.Config;
                if (config != null)
                    ApplyLockIconColor(itemStack, config.LockIconColor);

                ContainerHelper.InvalidateCraftingItemsCache();
                itemStack.xui?.PlayMenuClickSound();
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] ToggleLootSlotLock: {ex.Message}");
            }
        }

        public static void UpdateLootLockedSlotUI(XUiC_LootWindow window)
        {
            try
            {
                if (window == null) return;
                ApplyContainerLockUI(window.lootContainer?.GetItemStackControllers(), window.standardControls, true);
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] UpdateLootLockedSlotUI: {ex.Message}");
            }
        }

        public static void ToggleBagSlotLock(XUiC_BagContainer container, XUiC_ItemStack itemStack)
        {
            try
            {
                if (container == null || itemStack == null) return;
                if (container.standardControls != null && container.standardControls.UserLockMode) return;

                ItemStackGrid grid = container.Bag?.ItemGrid;
                if (grid == null || grid.SlotLocks == null) return;
                if (itemStack.SlotNumber < 0 || itemStack.SlotNumber >= grid.Length) return;

                itemStack.UserLockedSlot = !itemStack.UserLockedSlot;
                if (container.standardControls != null)
                {
                    container.UpdateLockedSlots(container.standardControls);
                }
                else
                {
                    grid.SetLocked(itemStack.SlotNumber, itemStack.UserLockedSlot);
                    container.onBagModified?.Invoke();
                }

                var config = ProxiStackMod.Instance?.Config;
                if (config != null)
                    ApplyLockIconColor(itemStack, config.LockIconColor);

                ContainerHelper.InvalidateCraftingItemsCache();
                itemStack.xui?.PlayMenuClickSound();
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] ToggleBagSlotLock: {ex.Message}");
            }
        }

        public static void UpdateBagLockedSlotUI(XUiC_BagContainer container)
        {
            try
            {
                if (container == null) return;
                ApplyContainerLockUI(container.GetItemStackControllers(), container.standardControls, true);
            }
            catch (Exception ex)
            {
                Log.Warning($"[ProxiStack] UpdateBagLockedSlotUI: {ex.Message}");
            }
        }
    }

    public enum ProxiStackType : byte
    {
        Stack = 0,
        Restock = 1
    }
}