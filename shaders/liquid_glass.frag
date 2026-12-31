#version 440

layout(location = 0) in vec2 qt_TexCoord0;
layout(location = 0) out vec4 fragColor;

layout(std140, binding = 0) uniform buf {
    mat4 qt_Matrix;        // 0..64
    float qt_Opacity;      // 64..68
    float uWidth;          // 68..72
    float uHeight;         // 72..76
    float uRadius;         // 76..80
    vec4 uTintColor;       // 80..96
    vec4 uAccentColor;     // 96..112
    float uBlurRadius;     // 112..116
    float uRefractStrength;// 116..120
    float uGlassMode;      // 120..124 (1.0 = Liquid Glass, 0.0 = Material 3)
    float uPad;            // 124..128
};

layout(binding = 1) uniform sampler2D backdropTex;

float roundedBoxSdf(vec2 p, vec2 b, float r) {
    vec2 q = abs(p) - b + vec2(r);
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
}

void main() {
    vec2 size = max(vec2(uWidth, uHeight), vec2(2.0));
    vec2 px = (qt_TexCoord0 - 0.5) * size;
    float r = min(uRadius, min(size.x, size.y) * 0.5);
    float dist = roundedBoxSdf(px, size * 0.5, r);

    // Smooth anti-aliased rounded mask
    float shapeAlpha = 1.0 - smoothstep(-0.75, 0.75, dist);
    if (shapeAlpha < 0.002) {
        fragColor = vec4(0.0);
        return;
    }

    if (uGlassMode < 0.5) {
        // Material 3 Expressive surface: rich tinted tonal container + crisp outline
        vec3 base = uTintColor.rgb;
        float borderBand = smoothstep(-1.4, -0.2, dist) * shapeAlpha;
        vec3 col = mix(base, mix(base, uAccentColor.rgb, 0.42), borderBand);
        float a = clamp(uTintColor.a, 0.0, 1.0) * shapeAlpha;
        fragColor = vec4(col * a, a) * qt_Opacity;
        return;
    }

    // Real GPU Liquid Glass: edge optical refraction + 9-tap frosted blur + specular top rim!
    vec2 nDir = normalize(px + vec2(1e-4));
    float edgeProximity = smoothstep(-28.0, 0.0, dist);
    vec2 refractOff = nDir * (edgeProximity * uRefractStrength * 0.018);

    vec2 texel = vec2(uBlurRadius) / size;
    vec2 uvBase = clamp(qt_TexCoord0 - refractOff, 0.002, 0.998);

    // Subtle chromatic dispersion along the curved glass bevel
    vec3 blurCol = vec3(0.0);
    const vec2 ring[8] = vec2[8](
        vec2( 1.0,  0.0), vec2(-1.0,  0.0),
        vec2( 0.0,  1.0), vec2( 0.0, -1.0),
        vec2( 0.71, 0.71), vec2(-0.71, 0.71),
        vec2( 0.71,-0.71), vec2(-0.71,-0.71)
    );
    blurCol += texture(backdropTex, uvBase).rgb * 0.24;
    for (int i = 0; i < 8; ++i) {
        vec2 off = ring[i] * texel;
        float rCh = texture(backdropTex, clamp(uvBase + off + refractOff * 0.18, 0.002, 0.998)).r;
        float gCh = texture(backdropTex, clamp(uvBase + off, 0.002, 0.998)).g;
        float bCh = texture(backdropTex, clamp(uvBase + off - refractOff * 0.18, 0.002, 0.998)).b;
        blurCol += vec3(rCh, gCh, bCh) * 0.095;
    }

    // Frosty obsidian glass tint + Monet chromatic reflection
    vec3 glass = mix(blurCol, uTintColor.rgb, clamp(uTintColor.a, 0.28, 0.88));

    // Specular curved top-left glass rim highlight (Liquid Glass signature!)
    float rim = smoothstep(-1.8, -0.25, dist);
    float topShine = clamp(1.0 - qt_TexCoord0.y * 1.45, 0.0, 1.0);
    vec3 rimCol = mix(vec3(0.85, 0.92, 1.0), uAccentColor.rgb, 0.45);
    glass += rimCol * rim * (0.28 + 0.48 * topShine);
    glass += vec3(1.0) * smoothstep(-2.2, 0.0, dist) * pow(topShine, 2.2) * 0.16;

    float outA = shapeAlpha * 0.96;
    fragColor = vec4(clamp(glass, 0.0, 1.0) * outA, outA) * qt_Opacity;
}
