namespace SWLOR.Game.Server.Domain.Companions
{
    public class TintMapProjectionRenderService : ITintMapProjectionRenderService
    {
        private readonly INeckModelRendererService _neckModelRenderer;
        private readonly IShoulderModelRendererService _shoulderModelRenderer;
        private readonly IPartSkinModelRendererService _partSkinModelRenderer;

        public TintMapProjectionRenderService(INeckModelRendererService neckModelRenderer,
            IShoulderModelRendererService shoulderModelRenderer, IPartSkinModelRendererService partSkinModelRenderer)
        {
            _neckModelRenderer = neckModelRenderer;
            _shoulderModelRenderer = shoulderModelRenderer;
            _partSkinModelRenderer = partSkinModelRenderer;
        }

        public void Apply(uint creature)
        {
            _neckModelRenderer.Apply(creature);
            _shoulderModelRenderer.Apply(creature);
            _partSkinModelRenderer.Apply(creature);
        }
    }
}
