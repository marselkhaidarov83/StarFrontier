# SF_07 — Editor camera zoom buttons
Base: stage-2a-prereliz @ 96f8bb69f48c753c700acaa4942db0406c9ba581.
SystemScene.unity: Canvas/SafeAreaRoot_BottomHud/SystemMapRightBottomHUD/ActionButtonsBlock (426864318); SystemCameraActionButtonsThreatPanelOffset2A (426864321), existing scene binding to primary button background. Editor-only runtime buttons, 90x90 layout inherited from ReturnToShipButton. Existing threat-panel offset preserved. MapCameraController.EditorZoomStep shares ApplyManualZoomSteps with mouse wheel; existing bounds, smoothing and manual zoom mode transitions preserved. SystemEditorZoomGlyph2A draws plus/minus magnifier. No Config, State, Save changes. Formal production mapping pending Navigator. Compile, tests, manual, Android and main integration pending.

## Кнопки в обычной игре — 14.12.2026

Кнопки `ZoomInButton` и `ZoomOutButton` создаются в том же блоке HUD в редакторе и сборке. В `SystemScene` им назначены готовые прозрачные спрайты `Assets/Art/Icons/ui_system_action_zoom_in.png` и `Assets/Art/Icons/ui_system_action_zoom_out.png` размером 256 × 256. Для рисунка использованы кнопки галактики, списка миссий, списка планет и журнала как визуальные образцы. Рамка, звёздный фон и знак входят в каждый PNG. Кнопки используют обычный компонент `Image` и цвета нажатия кнопки возврата к кораблю. Узел сохраняет отступ от списка угроз. Кнопки доступны, когда управление масштабом принадлежит камере системы. В боевом режиме они остаются видимыми и отключаются.

`MapCameraController.ZoomStep` использует прежний шаг кнопок 1,10 и общий путь ограничения, сглаживания и запоминания масштаба. Проверка новых кнопок в Unity и на Android предстоит.
