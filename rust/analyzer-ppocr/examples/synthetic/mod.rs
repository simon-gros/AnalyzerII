use ab_glyph::{Font, FontArc, ScaleFont, point};
pub const WIDTH: usize = 320;
pub const HEIGHT: usize = 96;
pub fn render(font: &FontArc, text: &str, size: f32, dark: bool) -> Vec<u8> {
    let (base, ink) = if dark { (28., 218.) } else { (255., 0.) };
    let mut image = vec![base as u8; WIDTH * HEIGHT * 4];
    let scaled = font.as_scaled(size);
    let mut x = 15.;
    for ch in text.chars() {
        let mut glyph = scaled.scaled_glyph(ch);
        glyph.position = point(x, 48. + size * 0.32);
        x += scaled.h_advance(glyph.id);
        if let Some(g) = font.outline_glyph(glyph) {
            let start = g.px_bounds().min;
            g.draw(|x, y, coverage| {
                let offset =
                    ((start.y as usize + y as usize) * WIDTH + start.x as usize + x as usize) * 4;
                image[offset..offset + 3].fill((base + (ink - base) * coverage).round() as u8);
            });
        }
    }
    assert!(x < WIDTH as f32);
    for pixel in image.as_chunks_mut::<4>().0 {
        pixel[3] = 255;
    }
    image
}
