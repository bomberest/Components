using UnityEngine;

namespace Anvelop.Components.Samples
{
    public class ColorBehaviour : MonoBehaviour
    {
        [SerializeField]
        private MeshRenderer _meshRenderer;

        [SerializeField]
        private ScriptableObject _scriptableObject;

        private IComponents _components;

        private void Awake()
        {
            _components = (_scriptableObject as IComponentsProvider)?.Components;
        }

        private void Update()
        {
            if (_meshRenderer == null) return;

            _meshRenderer.transform.Rotate(Vector3.up, Time.deltaTime * 100);

            if (_components == null)
            {
                return;
            }

            if (!_components.TryGet(out ColorComponent colorComponent))
            {
                return;
            }

            _meshRenderer.material.color = colorComponent.Color;
        }
    }
}