struct GlyphInstance
{
    float4 Rect;
    float4 EmRect;
    float4 Color;
    int4 Glyph;
    row_major float4x4 World;
    float4 ClipRect;
};

StructuredBuffer<GlyphInstance> Instances : register(t2);

cbuffer SlugConstants : register(b0)
{
    row_major float4x4 ViewProjection;
};

static const float2 Vertices[6] =
{
    float2(0, 0),
    float2(1, 0),
    float2(0, 1),
    float2(0, 1),
    float2(1, 0),
    float2(1, 1)
};

struct VSOutput
{
    float4 position : SV_Position;
    float4 color : U_COLOR;
    float2 texcoord : U_TEXCOORD;
    nointerpolation float4 banding : U_BANDING;
    nointerpolation int4 glyph : U_GLYPH;
    nointerpolation float4 clipRect : U_CLIPRECT;
};

VSOutput VSMain(uint vertexID : SV_VertexID, uint instanceID : SV_InstanceID)
{
    GlyphInstance instance = Instances[instanceID];

    float2 uv = Vertices[vertexID];

    float2 position = instance.Rect.xy + uv * instance.Rect.zw;

    float4 worldPosition = mul(float4(position, 0, 1), instance.World);

    VSOutput output;

    output.position = mul(worldPosition, ViewProjection);
    output.color = float4(instance.Color.rgb * instance.Color.a, instance.Color.a);

    output.texcoord = lerp(instance.EmRect.xy, instance.EmRect.zw, uv);

    output.banding = float4(0, 0, 0, 0);
    output.glyph = instance.Glyph;
    output.clipRect = instance.ClipRect;

    return output;
}