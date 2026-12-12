# Localization

The dialog follows the game's selected language. Coverage is based on the installed **v0.113.0 / Build 26625880**, whose main assembly SHA256 is A6CC282C52B96AD2E01D5692B1144B33AA8E3BA4E969582F648ECB13B2F751D7.

The authoritative list is LocManager.Languages / _supportedLanguages, confirmed against the game's localization directories. NLanguageDropdown contains names for additional languages that are not currently supported; those names are not treated as the supported-language list.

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

- src/Localization/<game ID>.json: 29 strings per language, covering titles, buttons, subscription states, errors, version conflicts, completion messages and restart instructions.
- Both compatibility DLLs embed all catalogs. No external localization installation or additional mod dependency is required.
- src/UI/DialogStrings.cs is shared by both game-version implementations. It uses LocManager.Instance.Language; only if the game language is unavailable does it consult the OS locale.
- An unknown language or missing translation falls back to English. Tests require every currently supported catalog to have complete, nonempty entries with matching format placeholders.
- Culture aliases preserve Simplified/Traditional Chinese and Latin American/Castilian Spanish distinctions. Generic es maps to Castilian Spanish; es-419 and other regional Spanish cultures map to Latin American Spanish. Brazilian Portuguese is the game's only Portuguese variant.
- Arabic uses explicit right-to-left layout and paragraph direction, including mixed-script version-conflict lines. Opaque mod IDs remain left-to-right; formatted IDs, versions and counts use Unicode directional isolates.
- The dialog retains Godot's native theme. Game script-font resources provide explicit fallback coverage for Chinese, Japanese, Korean, Thai and Arabic, when available in the running game version.
- Long action labels can move below the mod name and wrap. The footer switches to vertical actions when their translated minimum widths cannot fit. Detailed messages remain in the scroll area.

## Updating translations

Keep the same keys as eng.json. Preserve {0}, {1} and {2} exactly where required, including their meaning. Do not translate mod identifiers, version strings, AutoModSubscriber or Steam product names. Preserve meaningful line breaks. Result counts may use label-and-number wording to avoid incorrect plural forms.

Run the offline tests and both compatibility builds after editing. Runtime rendering is necessary to validate shaping, glyph coverage and geometry; successful JSON validation alone does not prove visual correctness. Runtime evidence is recorded in VALIDATION.md.
