# Bot Manager UI theme

Visual direction: compact industrial control console inspired by Endfield's restrained contrast. The application keeps its own layout, wording, and artwork.

## Color roles

| Role | Color | Use |
| --- | --- | --- |
| Page | `#EFEFEA` | Outer canvas and gaps |
| Surface | `#FFFFFF` | Cards, forms, grid cells |
| Surface header | `#E6E6E0` | Section and grid headers |
| Graphite | `#202223` | Standard active controls |
| Header graphite | `#141617` → `#2F3232` | Main and dialog bars |
| Signal yellow | `#F5D21B` | Main action, selection, section edge |
| Soft signal | `#FFF5BE` | Selected grid row and subtle hover |
| Border | `#C4C6BF` | Dividers and control outlines |
| Text | `#191B1B` | Primary labels |

Muted red is reserved for cancel, stop, and error states. The main status bar uses graphite with white text and a yellow signal rail.

## Components and motion

- Headers are near-black, with a 4 px yellow rail and a thin divider.
- Sections use square controls, a pale gray title bar, and a yellow signal strip. Main actions use yellow with dark text; secondary actions use white or gray.
- Checkboxes and grid check cells draw the same yellow checked state. Their underlying WinForms behavior and accessibility roles stay intact.
- On startup, a yellow band scans across each numbered section and its toggle for about 620 ms. An enabled action button gets one 650 ms signal sweep. Neither animation loops.
- The bottom status bar flashes its yellow edge and status text twice on launch, then stays graphite. Controlled windows show a graphite badge with the text `Đang điều khiển...` and two brief yellow flashes when the badge first appears.
- The maintenance warning alternates between yellow and graphite while active. If Windows client area animation is disabled or high contrast is enabled, transitions are skipped and the warning stays in a static high-contrast state.
