# ADR-0020: Every screen has its own resolution, and a free layout gives it its own place

- **Status:** Accepted. Not yet worn.
- **Date:** 2026-12-23

## Context
All screens shared one size, one distance, and one arrangement, and head tracking squeezed every screen into the glasses' forward view. The user wants to place each screen in space and to choose the resolution of each one.

## Decision
`WorkspaceOptions.Screens` holds one `ScreenSetup` per screen. Every value may be missing, which means automatic.

- **Resolution** counts in all layouts. In a shared picture (glasses anchor, or head tracking without the free layout) the screen keeps the shape of its resolution inside its share, and the picture is scaled.
- **Free layout** (`WorkspaceOptions.FreeLayout`, app head tracking only) places each screen by angle, width in metres, and distance. Screens tilt to face the user (`ScreenPlacement.FacesViewer`). The starting layout is three full-size screens around the user, and three more above them.
- Place, width, and distance change a running workspace. A resolution needs a new virtual monitor, so it waits for Apply.
- When a screen reaches outside the vertical view, nodding is added to the chosen tracking axes. Without it the screens follow the head up and that screen never comes into view.
- The desktop order follows the places: rows by height, left to right, all monitors touching.
- `WorkspaceOptions.DeskSide` puts the virtual screens to the right of the desk monitors (default), above the main one, or above all of them, in every layout. Above, the main monitor or the whole desk is centered under the lowest row, and the glasses go past the right end of everything.

## Consequences
- The free layout expects Follow, UltraWide Off, and Stabilizer off. Glasses anchor cannot have it, because the glasses hold one flat picture.
- Both eyes get the same picture, so distance changes the apparent size and the movement when leaning, not stereo depth.
- A resolution above what the glasses show at that size is scaled down without mipmaps, so small text blurs. The page says so.
- The desktop order is set at the start. Moving a screen past another one while running changes the mouse path only after Apply.

## Alternatives
- Free placement inside the anchor picture. The picture is too small for full-size screens.
- Dragging screens in the preview. Sliders came first; the preview already shows the result.
