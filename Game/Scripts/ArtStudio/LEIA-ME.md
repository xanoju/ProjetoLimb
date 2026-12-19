# ArtStudio — Motor Compartilhado de Recorte, Biblioteca e Filtros IAPunk

## Para qualquer pessoa (explicação simples)
Esta pasta é o **"coração compartilhado"** que alimenta as duas ferramentas visuais novas do jogo (**Sprites & HUD (SAM)** e **Mapas Parallax**).  
Tudo que você recorta de uma imagem (cantos de placa, prédios, árvores, moedas) e todos os filtros de cor/desgaste/contorno ficam guardados aqui para funcionar igualzinho nas duas telas.

## Para programadores (o que cada arquivo faz)
- `ArtFilterShader.cs`: aplica o shader `res://Shaders/IAPunkStyleFilter.gdshader` em tempo real, renderiza camadas SVG nativas (`Image.LoadSvgFromString`), formas chanfradas/gradientes, grades de pixels e atmosfera de mapa (céu, luz aditiva, névoa e partículas determinísticas), além de assar o resultado final via `SubViewport`.
- `ArtKitStore.cs`: gerencia a biblioteca compartilhada `Game/Art/IAPunk/KitLibrary/` (`library.json` + `pieces/*.png`), executa o fatiamento rápido sem GPU (`AlphaIslandDetector`) e dispara o worker local do SAM 3.1 (`VideoSpriteBackend` + `pose_sam31.py`) com suporte a múltiplas instâncias.
- `ArtFilterPanel.cs`: painel reutilizável de sliders + seletor de presets do Agente de Direção de Arte + banner ao vivo que verifica se os valores respeitam os `guardrails` de `iapunk_style_presets.json`.
- `ArtStudioPreviewCanvas.cs`: viewport interativo com zoom, pan, sobreposição de pontos/caixa para SAM 3.1 e corte retangular rápido.
