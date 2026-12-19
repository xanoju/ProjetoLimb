# Original visual direction artwork

Generated for this project using the built-in image generation tool on 25 October 2026. Prompts, hashes, dimensions and orientation are preserved in `provenance.json`. No Limbus Company image was supplied as an edit target or copied into these outputs.

- `background.png`: painted industrial rail platform, RGB, 1672×941.
- `mara.png`: original adult swordswoman, RGBA, 1136×1385, facing right.
- `rust.png`: original armored scavenger, RGBA, 1190×1322, facing left.

Visual inspection confirmed complete figures and weapons within the canvas. PNG decode via System.Drawing confirmed alpha zero at the top-left of both character files; the background is opaque. These are single illustrated poses, **not recovered native animations, Spine rigs, or frame sequences**. Presentation code may animate translation, rotation, recoil and scaling independently. Distinct attack anatomy requires additional authored frames or a proper rig.

Suggested normalized foot pivots: Mara about (0.42, 0.95), Rust about (0.64, 0.965). Align by the feet/body rather than canvas midpoint because weapons extend asymmetrically. Inspect final Godot composition after scaling.

## Additional original key poses

`mara-attack.png` and `mara-hit.png` were generated as edits of this project's own Mara idle illustration, preserving costume and identity. Both decode as 1136×1385 RGBA with transparent background. Pose prompts, hashes and approximate foot pivots are in `pose-provenance.json`. Attack has a wider low lunge and needs scaling by visible body extent rather than canvas height; its sword tip approaches the right edge. Hit uses backward recoil. These are authored key poses, not a continuous animation sequence or extracted Unity/Spine clips.
