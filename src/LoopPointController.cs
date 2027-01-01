using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static ATRACTool_Reloaded.Common;

namespace ATRACTool_Reloaded
{
    /// <summary>
    /// ループポイントに関する「状態の更新」と
    /// FormMain UI の同期をまとめるコントローラ
    /// </summary>
    internal static class LoopPointController
    {
        /// <summary>
        /// 単一／複数ファイル共通のループ開始位置の更新
        /// （Generic.* と FormMain のテキストボックスを更新）
        /// </summary>
        public static void UpdateLoopStart(long startSamples, uint buttonIndex)
        {
            if (FormMain.FormMainInstance is null)
            {
                FormMain.DebugWarn("[LoopPoint] UpdateLoopStart skipped: FormMain is not available.");
                return;
            }

            if (startSamples is < 0 or > int.MaxValue)
            {
                FormMain.DebugWarn($"[LoopPoint] Update start skipped: value out of range. samples={startSamples}");
                return;
            }

            var main = FormMain.FormMainInstance;
            bool indexedLoopState = UsesIndexedLoopState();
            FormMain.DebugInfo($"[LoopPoint] Update start. samples={startSamples}, buttonIndex={buttonIndex}, indexed={indexedLoopState}");

            // FormMain 側のテキストボックスを更新
            main.textBox_LoopStart.Text = startSamples.ToString();

            if (indexedLoopState)
            {
                int idx = GetRequestedIndex(buttonIndex);
                EnsureLoopArraysForIndex(idx);

                Generic.MultipleLoopStarts[idx] = (int)startSamples;
                Generic.MultipleFilesLoopOKFlags[idx] =
                    Generic.MultipleLoopEnds[idx] > Generic.MultipleLoopStarts[idx];
                SyncAtracMetadataBuffer(idx);
            }
            else
            {
                EnsureLoopArraysForIndex(0);
                Generic.MultipleLoopStarts[0] = (int)startSamples;
                if (Generic.MultipleLoopEnds[0] > Generic.MultipleLoopStarts[0])
                {
                    Generic.MultipleFilesLoopOKFlags[0] = true;
                    Generic.LoopStartNG = false;
                }
                else
                {
                    Generic.MultipleFilesLoopOKFlags[0] = false;
                    // テキストボックスが空なら NG フラグ
                    Generic.LoopStartNG = string.IsNullOrWhiteSpace(main.textBox_LoopStart.Text);
                }

                Debug.WriteLine("[Flag] LoopStartNG: " + Generic.LoopStartNG);
                FormMain.DebugInfo($"[LoopPoint] Flags updated. index=0, ok={Generic.MultipleFilesLoopOKFlags[0]}, loopStartNG={Generic.LoopStartNG}");
            }
            int updatedIndex = indexedLoopState ? GetRequestedIndex(buttonIndex) : 0;
            FormMain.DebugInfo($"[LoopPoint] Start updated. index={updatedIndex}, start={Generic.MultipleLoopStarts[updatedIndex]}, ok={Generic.MultipleFilesLoopOKFlags[updatedIndex]}");
        }

        /// <summary>
        /// 単一／複数ファイル共通のループ終了位置の更新
        /// （Generic.* と FormMain のテキストボックスを更新）
        /// </summary>
        public static void UpdateLoopEnd(long endSamples, uint buttonIndex)
        {
            if (FormMain.FormMainInstance is null)
            {
                FormMain.DebugWarn("[LoopPoint] UpdateLoopEnd skipped: FormMain is not available.");
                return;
            }

            if (endSamples is < 0 or > int.MaxValue)
            {
                FormMain.DebugWarn($"[LoopPoint] Update end skipped: value out of range. samples={endSamples}");
                return;
            }

            var main = FormMain.FormMainInstance;
            bool indexedLoopState = UsesIndexedLoopState();
            FormMain.DebugInfo($"[LoopPoint] Update end. samples={endSamples}, buttonIndex={buttonIndex}, indexed={indexedLoopState}");

            // FormMain 側のテキストボックスを更新
            main.textBox_LoopEnd.Text = endSamples.ToString();

            if (indexedLoopState)
            {
                int idx = GetRequestedIndex(buttonIndex);
                EnsureLoopArraysForIndex(idx);

                Generic.MultipleLoopEnds[idx] = (int)endSamples;
                Generic.MultipleFilesLoopOKFlags[idx] =
                    Generic.MultipleLoopEnds[idx] > Generic.MultipleLoopStarts[idx];
                SyncAtracMetadataBuffer(idx);
            }
            else
            {
                EnsureLoopArraysForIndex(0);
                Generic.MultipleLoopEnds[0] = (int)endSamples;
                if (Generic.MultipleLoopEnds[0] > Generic.MultipleLoopStarts[0])
                {
                    Generic.MultipleFilesLoopOKFlags[0] = true;
                    Generic.LoopEndNG = false;
                }
                else
                {
                    Generic.MultipleFilesLoopOKFlags[0] = false;
                    Generic.LoopEndNG = string.IsNullOrWhiteSpace(main.textBox_LoopEnd.Text);
                }

                Debug.WriteLine("[Flag] LoopEndNG: " + Generic.LoopEndNG);
                FormMain.DebugInfo($"[LoopPoint] Flags updated. index=0, ok={Generic.MultipleFilesLoopOKFlags[0]}, loopEndNG={Generic.LoopEndNG}");
            }
            int updatedIndex = indexedLoopState ? GetRequestedIndex(buttonIndex) : 0;
            FormMain.DebugInfo($"[LoopPoint] End updated. index={updatedIndex}, end={Generic.MultipleLoopEnds[updatedIndex]}, ok={Generic.MultipleFilesLoopOKFlags[updatedIndex]}");
        }

        public static void UpdateLoopPointsBySourceIndex(int sourceIndex, int? startSamples, int? endSamples)
        {
            if (sourceIndex < 0)
            {
                FormMain.DebugWarn($"[LoopPoint] Update by source skipped: invalid index. sourceIndex={sourceIndex}");
                return;
            }

            EnsureLoopArraysForIndex(sourceIndex);

            int start = Math.Max(0, startSamples.GetValueOrDefault());
            int end = Math.Max(0, endSamples.GetValueOrDefault());

            Generic.MultipleLoopStarts[sourceIndex] = start;
            Generic.MultipleLoopEnds[sourceIndex] = end;
            Generic.MultipleFilesLoopOKFlags[sourceIndex] =
                startSamples.HasValue &&
                endSamples.HasValue &&
                end > start;

            SyncAtracMetadataBuffer(sourceIndex);
            FormMain.DebugInfo($"[LoopPoint] Source updated. sourceIndex={sourceIndex}, start={start}, end={end}, ok={Generic.MultipleFilesLoopOKFlags[sourceIndex]}");
        }

        private static void SyncAtracMetadataBuffer(int sourceIndex)
        {
            if (sourceIndex < 0 ||
                sourceIndex >= Generic.MultipleLoopStarts.Length ||
                sourceIndex >= Generic.MultipleLoopEnds.Length ||
                Generic.ATRACMultiMetadataBuffer is null ||
                Generic.ATRACMultiMetadataBuffer.GetLength(0) <= sourceIndex ||
                Generic.ATRACMultiMetadataBuffer.GetLength(1) < 2)
            {
                return;
            }

            Generic.ATRACMultiMetadataBuffer[sourceIndex, 0] = Generic.MultipleLoopStarts[sourceIndex];
            Generic.ATRACMultiMetadataBuffer[sourceIndex, 1] = Generic.MultipleLoopEnds[sourceIndex];
        }

        private static void EnsureLoopArraysForIndex(int sourceIndex)
        {
            int requiredLength = sourceIndex + 1;

            if (Generic.MultipleLoopStarts is null || Generic.MultipleLoopStarts.Length < requiredLength)
                Array.Resize(ref Generic.MultipleLoopStarts, requiredLength);

            if (Generic.MultipleLoopEnds is null || Generic.MultipleLoopEnds.Length < requiredLength)
                Array.Resize(ref Generic.MultipleLoopEnds, requiredLength);

            if (Generic.MultipleFilesLoopOKFlags is null || Generic.MultipleFilesLoopOKFlags.Length < requiredLength)
                Array.Resize(ref Generic.MultipleFilesLoopOKFlags, requiredLength);
        }

        /// <summary>
        /// FormMain 側のループ UI を無効化（LPC 側から呼び出す）
        /// </summary>
        public static void DisableMainLoopUi()
        {
            if (FormMain.FormMainInstance is null)
                return;

            var main = FormMain.FormMainInstance;

            main.groupBox_Loop.Enabled = false;
            main.textBox_LoopStart.Enabled = false;
            main.textBox_LoopEnd.Enabled = false;
            main.label_LoopStart.Enabled = false;
            main.label_LoopEnd.Enabled = false;
            main.label_SSample.Enabled = false;
            main.label_ESample.Enabled = false;
        }

        /// <summary>
        /// FormMain 側のループ UI を有効化（LPC 側から呼び出す）
        /// </summary>
        public static void EnableMainLoopUi()
        {
            if (FormMain.FormMainInstance is null)
                return;

            var main = FormMain.FormMainInstance;

            main.groupBox_Loop.Enabled = true;
            main.textBox_LoopStart.Enabled = true;
            main.textBox_LoopEnd.Enabled = true;
            main.label_LoopStart.Enabled = true;
            main.label_LoopEnd.Enabled = true;
            main.label_SSample.Enabled = true;
            main.label_ESample.Enabled = true;
        }

        private static int GetRequestedIndex(uint buttonIndex)
        {
            return UsesIndexedLoopState() && buttonIndex > 0
                ? checked((int)buttonIndex - 1)
                : 0;
        }

        private static bool TryGetExistingIndex(uint buttonIndex, out int index)
        {
            index = GetRequestedIndex(buttonIndex);
            int availableLength = Math.Min(
                Generic.MultipleLoopStarts?.Length ?? 0,
                Math.Min(
                    Generic.MultipleLoopEnds?.Length ?? 0,
                    Generic.MultipleFilesLoopOKFlags?.Length ?? 0));
            return index >= 0 && index < availableLength;
        }

        private static bool UsesIndexedLoopState()
        {
            return Generic.IsOpenMulti ||
                (Generic.IsNus3Bank &&
                 Generic.IsPlaybackNus3Bank &&
                 Generic.pATRACOpenFilePaths is { Length: > 1 });
        }

        /// <summary>
        /// 指定ファイル（ボタン）のループ状態を取得します。
        /// </summary>
        public static (int Start, int End, bool IsLoopOk) GetLoopState(uint buttonIndex)
        {
            if (Generic.MultipleLoopStarts is null || Generic.MultipleLoopEnds is null || Generic.MultipleFilesLoopOKFlags is null ||
                Generic.MultipleLoopStarts.Length == 0 || Generic.MultipleLoopEnds.Length == 0 || Generic.MultipleFilesLoopOKFlags.Length == 0)
            {
                return (0, 0, false);
            }

            if (!TryGetExistingIndex(buttonIndex, out int idx))
                return (0, 0, false);

            int start = Generic.MultipleLoopStarts[idx];
            int end = Generic.MultipleLoopEnds[idx];
            bool ok = Generic.MultipleFilesLoopOKFlags[idx] && start >= 0 && end > start;

            return (start, end, ok);
        }

        /// <summary>
        /// 指定ファイル（ボタン）のループ情報をリセットします。
        /// </summary>
        public static void ResetLoop(uint buttonIndex)
        {
            int idx = GetRequestedIndex(buttonIndex);
            EnsureLoopArraysForIndex(idx);
            FormMain.DebugInfo($"[LoopPoint] Reset. buttonIndex={buttonIndex}, index={idx}");

            Generic.MultipleLoopStarts[idx] = 0;
            Generic.MultipleLoopEnds[idx] = 0;
            Generic.MultipleFilesLoopOKFlags[idx] = false;
            SyncAtracMetadataBuffer(idx);

            if (FormMain.FormMainInstance is null)
                return;

            // 単一ファイル時のみ NG フラグとテキストボックスを同期
            if (!UsesIndexedLoopState())
            {
                var main = FormMain.FormMainInstance;

                main.textBox_LoopStart.Text = string.Empty;
                main.textBox_LoopEnd.Text = string.Empty;

                Generic.LoopStartNG = true;
                Generic.LoopEndNG = true;
            }
        }

        /// <summary>
        /// Generic のループ情報を基に、FormMain 側のテキストボックスと NG フラグを同期します。
        /// </summary>
        public static void SyncMainLoopTextFromGeneric(uint buttonIndex)
        {
            if (FormMain.FormMainInstance is null)
                return;

            var main = FormMain.FormMainInstance;
            if (!TryGetExistingIndex(buttonIndex, out int idx))
            {
                main.textBox_LoopStart.Text = string.Empty;
                main.textBox_LoopEnd.Text = string.Empty;
                return;
            }

            int start = Generic.MultipleLoopStarts[idx];
            int end = Generic.MultipleLoopEnds[idx];
            bool isLoopOk = Generic.MultipleFilesLoopOKFlags[idx] && start >= 0 && end > start;

            main.textBox_LoopStart.Text = isLoopOk ? start.ToString() : string.Empty;
            main.textBox_LoopEnd.Text = isLoopOk ? end.ToString() : string.Empty;

            // 単一ファイル時だけ NG フラグも更新（従来仕様を維持）
            if (!UsesIndexedLoopState())
            {
                Generic.LoopStartNG = string.IsNullOrWhiteSpace(main.textBox_LoopStart.Text);
                Generic.LoopEndNG = string.IsNullOrWhiteSpace(main.textBox_LoopEnd.Text);

                Debug.WriteLine("[Flag] LoopStartNG: " + Generic.LoopStartNG);
                Debug.WriteLine("[Flag] LoopEndNG: " + Generic.LoopEndNG);
                FormMain.DebugInfo($"[LoopPoint] Flags updated. index={idx}, ok={isLoopOk}, loopStartNG={Generic.LoopStartNG}, loopEndNG={Generic.LoopEndNG}");
            }
        }
    }
}
