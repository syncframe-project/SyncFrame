#version 440

layout(location = 0) in vec2 qt_TexCoord0;
layout(location = 0) out vec4 fragColor;

layout(std140, binding = 0) uniform buf {
    mat4 qt_Matrix;
    float qt_Opacity;
    float uWidth;
    float uHeight;
    float uRadius;
    vec4 uPrimaryColor;
    vec4 uSecondaryColor;
    float uBlurLevel;
    float uPad1;
    float uPad2;
    float uPad3;
};

float sdRoundedRect(vec2 p, vec2 b, float r) {
    vec2 q = abs(p) - b + vec2(r);
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
}

float hash12(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

void main() {
    vec2 size = vec2(max(2.0, uWidth), max(2.0, uHeight));
    vec2 px = qt_TexCoord0 * size;
    vec2 halfSize = size * 0.5;
    float rad = min(uRadius, min(halfSize.x, halfSize.y));
    float d = sdRoundedRect(px - halfSize, halfSize - vec2(1.0), rad);

    float mask = 1.0 - smoothstep(-0.75, 0.75, d);
    if (mask <= 0.001) {
        fragColor = vec4(0.0);
        return;
    }

    vec2 uv = qt_TexCoord0;

    float edgeFactor = clamp(1.0 - clamp(-d / 38.0, 0.0, 1.0), 0.0, 1.0);
    vec3 baseRgb = mix(vec3(0.032, 0.042, 0.072), vec3(0.060, 0.072, 0.118), edgeFactor * 0.75);

    float g1 = smoothstep(0.95, 0.0, length(uv - vec2(0.14, 0.08)));
    float g2 = smoothstep(1.05, 0.0, length(uv - vec2(0.88, 0.90)));
    baseRgb += uPrimaryColor.rgb * (g1 * 0.11);
    baseRgb += uSecondaryColor.rgb * (g2 * 0.09);

    float diag = exp(-pow((uv.x * 0.55 + uv.y * 0.85) - 0.18, 2.0) * 18.0);
    float topSheen = smoothstep(0.16, 0.0, uv.y) * 0.10;
    baseRgb += vec3(0.90, 0.95, 1.0) * (diag * 0.065 + topSheen);

    float grain = (hash12(floor(px)) - 0.5) * (0.018 + uBlurLevel * 0.022);
    baseRgb += vec3(grain);

    float rim = (1.0 - smoothstep(0.0, 1.65, abs(d))) * mask;
    float innerBevel = smoothstep(-3.2, -0.8, d) * smoothstep(0.0, -0.8, d);
    float bevelDir = clamp(1.0 - (uv.x * 0.45 + uv.y * 0.75), 0.15, 1.0);
    vec3 rimColor = mix(uPrimaryColor.rgb, uSecondaryColor.rgb, clamp(uv.x * 0.7 + uv.y * 0.3, 0.0, 1.0));
    vec3 finalRim = mix(rimColor, vec3(0.96, 0.98, 1.0), bevelDir * 0.62);

    float bodyAlpha = clamp(0.12 + uBlurLevel * 0.24 + edgeFactor * 0.08, 0.10, 0.46);
    vec3 col = mix(baseRgb, finalRim, clamp(rim * 0.78 + innerBevel * bevelDir * 0.24, 0.0, 1.0));
    float alpha = clamp(max(bodyAlpha, rim * 0.84), 0.0, 1.0) * mask * qt_Opacity;

    fragColor = vec4(col * alpha, alpha);
}
