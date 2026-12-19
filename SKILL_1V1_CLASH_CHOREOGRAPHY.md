# SKILL: 1v1 Clash Choreography, Coin Timing, VFX & Dynamic Framing (Godot 4.6 .NET / C#)

## 1. REGRA DE OURO (ARQUITETURA)
- O `Core` determinístico calcula TODA a luta antes de qualquer animação tocar e gera um `ClashTimeline` (lista ordenada de eventos).
- A camada Visual (`ClashDirector.cs`) NÃO calcula dano, probabilidade ou regras. Ela é apenas um player assíncrono (`async Task`) que lê o `ClashTimeline` e sincroniza Sprites, Moedas, VFX, Câmera e Moldura.
- Todos os sprites são alinhados pelos pés (`foot-aligned`). O ponto de colisão (`ClashPoint`) é sempre o ponto médio horizontal entre os dois lutadores na altura do torso (`Vector2.Up * 96f`).

## 2. SCHEMA DE DADOS (CONTRATO CORE -> VISUAL)
Toda ação de combate 1v1 deve ser serializada ou passada em memória seguindo este schema exato:

```json
{
  "clash_id": "turn_01_clash_01",
  "clash_anchor_x": 0.0,
  "attacker_id": "char_a",
  "defender_id": "char_b",
  "exchanges": [
    {
      "exchange_index": 0,
      "attacker_coin": { "is_heads": true, "power": 14, "anim_name": "punch_right", "fps": 12, "impact_frame": 4 },
      "defender_coin": { "is_heads": false, "power": 9, "anim_name": "guard_high", "fps": 12, "impact_frame": 3 },
      "winner_id": "char_a",
      "broken_coin_owner": "char_b",
      "hitstop_ms": 95,
      "camera_zoom": 1.28,
      "frame_margin_px": 48,
      "vfx_preset": "clash_spark_heavy"
    }
  ],
  "unopposed_hits": [
    {
      "hit_index": 0,
      "attacker_id": "char_a",
      "anim_name": "uppercut",
      "fps": 14,
      "impact_frame": 5,
      "damage": 24,
      "is_stagger": true,
      "hitstop_ms": 130,
      "camera_zoom": 1.42,
      "frame_margin_px": 72,
      "vfx_preset": "impact_slash_crit"
    }
  ]
}
```

## 3. TIMELINE EXATA DE EXECUÇÃO (SINCRONIA DE FRAMES)
1. **ENGAGEMENT (0.00s -> 0.25s):** Mover lutadores via Tween Cubic Out até `clash_anchor_x ± 64px` em `dash`; ativar `CombatFrameOverlay` (`0px -> 24px`); câmera `1.0 -> 1.12`.
2. **WIND-UP & COIN FLIP (Sincronizado pelo `impact_frame`):** `lead_time = impact_frame / (float)fps`; disparar animação + giro de moeda (`lead_time * 0.85f`); aguardar `lead_time`.
3. **IMPACT MOMENT (Frame Exato da Colisão):** Instanciar VFX no `ClashPoint` + quebra visual da moeda + Hitstop (`SpeedScale = 0` nos sprites e VFX por `hitstop_ms`, SEM `Engine.TimeScale = 0`) + Micro Zoom Punch (retorno suave em `0.18s`) + Screen Shake (`6px..12px` em `0.15s`) + Tranco/glow da moldura + Knockback curto no perdedor (`±18px`).
4. **UNOPPOSED HITS:** Repetir Wind-up -> Impact -> Hitstop para cada golpe final, aumentando `camera_zoom` e fechando `CombatFrameOverlay` até `72px` no golpe final.
5. **RESET (0.30s):** Retornar `CombatFrameOverlay` para `0px`, câmera para `1.0`, lutadores às posições base.

## 4. ESPECIFICAÇÃO DA MOLDURA DINÂMICA (`CombatFrameOverlay`)
- `CanvasLayer` (`Layer = 10`) com `ColorRect` em tela cheia + `CombatFrameOverlay.gdshader`.
- Parâmetros animáveis via `Tween`: `top_bottom_crop`, `frame_offset` (tranco vetorial `±12px` na direção do golpe), `border_thickness`, `border_glow` (pisca branco/laranja no `impact_frame`).

## 5. ESPECIFICAÇÃO DE VFX PROCEDURAL (`CollisionVfxFactory.cs`)
- `clash_spark_heavy`: `GPUParticles2D` (`OneShot`, `Explosiveness = 1.0`, `Amount = 18`, radial `300-600 px/s`, damping forte) + `ImpactFlash` (`Polygon2D` estrela de 4 pontas `(0.2, 2.5) -> (3.0, 0.0)` em `0.09s`) + `ShockwaveRing` (`ColorRect` + `ShockwaveRing.gdshader` em `0.15s`).
- `impact_slash_crit`: `Line2D` com curva Bézier de 3 pontos e gradiente transparente nas pontas (`18px -> 0px` em `0.12s`).
