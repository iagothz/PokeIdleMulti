using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace PokeIdleMulti;

internal static class ImagemWic
{
    private const uint LadoMaximo = 4096;
    private const int SemPontilhado = 0;
    private const int EscalaFant = 3;
    private static readonly Guid ClasseDaFabrica = new("cacaf262-9370-4615-a13b-9f5539da4c0a");
    private static readonly Guid Pbgra32 = new("6fddc324-4e03-4bfe-b185-3d77768dc910");

    public static Bitmap Miniatura(byte[] dados, int lado)
    {
        var objetos = new List<object>();
        T Guardar<T>(T objeto) where T : class
        {
            objetos.Add(objeto);
            return objeto;
        }
        try
        {
            var fabrica = Guardar((IWICImagingFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(ClasseDaFabrica, true)!)!);
            var fluxo = Guardar(SHCreateMemStream(dados, (uint)dados.Length) ?? throw new InvalidDataException("sem memória para a foto"));
            fabrica.CreateDecoderFromStream(fluxo, IntPtr.Zero, 0, out var decodificador);
            Guardar(decodificador);
            decodificador.GetFrame(0, out var quadro);
            Guardar(quadro);
            quadro.GetSize(out var largura, out var altura);
            if (largura == 0 || altura == 0 || largura > LadoMaximo || altura > LadoMaximo)
                throw new InvalidDataException("foto com tamanho fora do limite");
            fabrica.CreateBitmapScaler(out var escala);
            Guardar(escala);
            escala.Initialize(quadro, (uint)lado, (uint)lado, EscalaFant);
            fabrica.CreateFormatConverter(out var conversor);
            Guardar(conversor);
            var formato = Pbgra32;
            conversor.Initialize((IWICBitmapSource)escala, ref formato, SemPontilhado, IntPtr.Zero, 0, 0);
            return Copiar(conversor, lado);
        }
        finally
        {
            for (var i = objetos.Count - 1; i >= 0; i--)
                Marshal.ReleaseComObject(objetos[i]);
        }
    }

    private static Bitmap Copiar(IWICFormatConverter origem, int lado)
    {
        var imagem = new Bitmap(lado, lado, PixelFormat.Format32bppPArgb);
        try
        {
            var area = imagem.LockBits(new Rectangle(0, 0, lado, lado), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                origem.CopyPixels(IntPtr.Zero, (uint)area.Stride, (uint)(area.Stride * lado), area.Scan0);
            }
            finally
            {
                imagem.UnlockBits(area);
            }
            return imagem;
        }
        catch
        {
            imagem.Dispose();
            throw;
        }
    }

    [DllImport("shlwapi.dll")]
    private static extern IStream? SHCreateMemStream(byte[] dados, uint tamanho);

    [ComImport, Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWICImagingFactory
    {
        void CreateDecoderFromFilename();
        void CreateDecoderFromStream(IStream fluxo, IntPtr fornecedor, uint opcoes, out IWICBitmapDecoder decodificador);
        void CreateDecoderFromFileHandle();
        void CreateComponentInfo();
        void CreateDecoder();
        void CreateEncoder();
        void CreatePalette();
        void CreateFormatConverter(out IWICFormatConverter conversor);
        void CreateBitmapScaler(out IWICBitmapScaler escala);
    }

    [ComImport, Guid("9edde9e7-8dee-47ea-99df-e6faf2ed44bf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWICBitmapDecoder
    {
        void QueryCapability();
        void Initialize();
        void GetContainerFormat();
        void GetDecoderInfo();
        void CopyPalette();
        void GetMetadataQueryReader();
        void GetPreview();
        void GetColorContexts();
        void GetThumbnail();
        void GetFrameCount(out uint quantos);
        void GetFrame(uint indice, out IWICBitmapSource quadro);
    }

    [ComImport, Guid("00000120-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWICBitmapSource
    {
        void GetSize(out uint largura, out uint altura);
    }

    [ComImport, Guid("00000302-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWICBitmapScaler
    {
        void GetSize(out uint largura, out uint altura);
        void GetPixelFormat();
        void GetResolution();
        void CopyPalette();
        void CopyPixels();
        void Initialize(IWICBitmapSource origem, uint largura, uint altura, int modo);
    }

    [ComImport, Guid("00000301-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWICFormatConverter
    {
        void GetSize(out uint largura, out uint altura);
        void GetPixelFormat();
        void GetResolution();
        void CopyPalette();
        void CopyPixels(IntPtr area, uint passo, uint tamanho, IntPtr destino);
        void Initialize(IWICBitmapSource origem, ref Guid formato, int pontilhado, IntPtr paleta, double limiteAlfa, int traducao);
    }
}
