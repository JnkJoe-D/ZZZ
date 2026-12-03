namespace ATEditor.Runtime
{
    /// <summary>可选寻址契约；后端统一地址别名，已规范地址应原样返回。缓存不按显示名称猜测身份。</summary>
    public interface IAssetAddressNormalizer
    {
        string NormalizeAddress(string address);
    }
}
