cbuffer SlugConstants : register(b0)
{
    row_major float4x4 WorldViewProjection;
    float4 Color;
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
};

VSOutput VSMain(uint vertexID : SV_VertexID)
{
    float2 position = Vertices[vertexID];

    VSOutput output;

    output.position = mul(float4(position, 0, 1), WorldViewProjection);
    output.color = float4(Color.rgb * Color.a, Color.a);
    output.texcoord = position;
    output.banding = float4(0, 0, 0, 0);
    output.glyph = int4(0, 0, 0, 0);

    return output;
}