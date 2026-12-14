# AeroUI

Local uGUI component layer for AeroPulse Quest built on top of the existing XR Hands / Meta Aim input stack.

- Design intent & boundaries: [../../DESIGN.md](../../DESIGN.md)
- Numeric tokens & layout code: `AeroUiTokens.cs`, `AeroHudView.cs`, `AeroHudSettingsView.cs`, `AeroGlassOpacityController.cs`
- Fonts & glass base licenses: Inter (`Resources/AeroUI/Fonts/OFL.txt`), AeroPulse SC (`Resources/AeroUI/Fonts/AeroPulseSC-License.txt`), JetStyle (`Resources/JetStyle/LICENSE.md`)

**Boundaries**: Glass uses a static panorama cubemap approximation (not live passthrough blur); vitals and routes are offline simulated data with no GPS or sensor link.
