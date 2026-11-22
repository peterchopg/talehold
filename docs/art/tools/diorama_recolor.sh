#!/bin/sh
# 3D 디오라마 시험(09 9.0.11): KayKit 아틀라스를 공통 색상표로 다시 칠하고 주민별 피부·머리·개인 색을 바꾼다.
# 칸 좌표(열,행)는 DioramaInspect.Dump의 PART cells 결과에서 골랐다.
set -e
P="python -I docs/art/tools/palette3d.py"; K=Assets/Art3D/KayKit; O=Assets/Art3D/Palette/Recolored
$P palette
$P recolor $K/Restaurant/restaurantbits_texture.png $O/restaurant_pal.png
$P recolor $K/Furniture/furniturebits_texture.png $O/furniture_pal.png
$P recolor $K/Forest/forest_texture.png $O/forest_pal.png
$P recolor $K/Medieval/hexagons_medieval.png $O/medieval_pal.png
# 가론: 오크 초록 피부, 짙은 머리, 올리브 웃옷, 개인 색 호박
$P recolor $K/Characters/barbarian_texture.png $O/garon_pal.png --override "0,0=#7f9a55" --override "7,0=#7f8a45" --override "1,0=#3b2a20" --override "6,0=#e0a838"
# 브론: 드워프 피부, 구리빛 머리·수염, 가죽, 개인 색 벽돌
$P recolor $K/Characters/barbarian_texture.png $O/bron_pal.png --override "0,0=#e3a983" --override "1,0=#b8643c" --override "7,0=#5e4232" --override "6,0=#9c4a32"
# 미라: 크림 옷, 적갈색 머리, 개인 색 저녁 파랑
$P recolor $K/Characters/rogue_texture.png $O/mira_pal.png --override "0,1=#f3e6c8" --override "5,0=#4f6a86" --override "1,0=#9c4a32"
# 적 더미(성능 측정용): 기사 몸을 짙은 적색·쇠색으로
$P recolor $K/Characters/knight_texture.png $O/enemy_pal.png --override "0,1=#7a3b3b" --override "3,0=#4a525c"
# VARCO 3D 소품(원안 → VARCO 3D, DioramaTools.ExtractVarco로 꺼낸 base_color)
for id in anvil hearth bread_basket; do
  $P recolor Assets/Art3D/Props/$id/Textures/base_color.png Assets/Art3D/Props/$id/Textures/${id}_pal.png --cells 1x1
done
