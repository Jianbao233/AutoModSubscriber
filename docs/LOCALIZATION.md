# Localization

The mismatch dialog and restore controls follow the game's selected language. The 17 language codes match **v0.115.0 / Build 27301894**. The installed game and the SDK have the same sts2.dll SHA256 of `395DC11003EA6ABED934D9CE13CEC62C151715B30399A0D7805978A4E3BDBBF0`.

Use `LocManager.Languages` and `_supportedLanguages` to identify the supported languages. The game ships matching localization directories. The recovery instructions use the game's `main_menu_ui.SETTINGS` and `settings_ui.MODDING_SCREEN_BUTTON_LABEL` labels.

| Game ID | Language | Culture |
|---|---|---|
| eng | English | en |
| ara | العربية — Arabic | ar |
| zhs | 简体中文 — Simplified Chinese | zh-Hans |
| zht | 繁體中文 — Traditional Chinese | zh-Hant |
| deu | Deutsch — German | de |
| esp | Español (Latinoamérica) | es-419 |
| fra | Français — French | fr |
| ind | Bahasa Indonesia — Indonesian | id |
| ita | Italiano — Italian | it |
| jpn | 日本語 — Japanese | ja |
| kor | 한국어 — Korean | ko |
| pol | Polski — Polish | pl |
| ptb | Português Brasileiro | pt-BR |
| rus | Русский — Russian | ru |
| spa | Español (Castellano) | es-ES |
| tha | ไทย — Thai | th |
| tur | Türkçe — Turkish | tr |

Arabic is in the current game's supported list but hidden from the normal language dropdown. It is included here. The mod does not change the game's language menu.

## Implementation

- Each `src/Localization/<game ID>.json` contains 49 strings, including separate messages for missing, disabled and failed mods, activation, backup and restore.
- The mod embeds all catalogs in its DLL. No extra installation or mod dependency is required.
- `src/UI/DialogStrings.cs` reads `LocManager.Instance.Language` and consults the OS locale only when the game language is unavailable.
- An unknown language or missing translation falls back to English. Tests require every currently supported catalog to have complete, nonempty entries with matching format placeholders.
- Culture aliases preserve Simplified/Traditional Chinese and Latin American/Castilian Spanish distinctions. Generic es maps to Castilian Spanish; es-419 and other regional Spanish cultures map to Latin American Spanish. Brazilian Portuguese is the game's only Portuguese variant.
- Arabic uses explicit right-to-left layout and paragraph direction, including mixed-script version-conflict lines. Opaque mod IDs remain left-to-right; formatted IDs, versions and counts use Unicode directional isolates.
- The dialog retains Godot's native theme. Game script-font resources provide explicit fallback coverage for Chinese, Japanese, Korean, Thai and Arabic, when available in the running game version.
- Long action labels can move below the mod name and wrap. The footer switches to vertical actions when their translated minimum widths cannot fit. Per-mod explanations stay in the scroll area. The latest action result appears above the footer.

## Updating translations

Keep the same keys as eng.json. Preserve {0}, {1} and {2} exactly where required, including their meaning. Do not translate mod identifiers, version strings, AutoModSubscriber or Steam product names. Preserve meaningful line breaks. Result counts may use label-and-number wording to avoid incorrect plural forms.

For `HintSubscribeDone`, {0} counts mods queued for the next launch and {1} counts unresolved items. Only a restart can confirm that the mods loaded. For `HintEnabled` and `HintDisableDone`, {0} counts successful changes and {1} counts failures. Keep the restore confirmation explicit about returning to the first backup, disabling subsequent additions from auto-subscribe and keeping subscriptions and files.

Run the offline tests and rebuild the mod after editing. Verify shaping, glyph coverage and control geometry in Godot. See VALIDATION.md for runtime evidence.
