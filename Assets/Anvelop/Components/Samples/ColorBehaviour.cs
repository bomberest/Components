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
        private ColorComponent _component;

        private void Awake()
        {
            _components = (_scriptableObject as IComponentsProvider)?.Components;

            if (_components != null && _components.TryGet(out ColorComponent colorComponent))
            {
                _component = colorComponent;
            }
        }

        private void Update()
        {
            if (_meshRenderer == null) return;

            _meshRenderer.transform.Rotate(Vector3.up, Time.deltaTime * 100);

            if (_component != null)
            {
                _meshRenderer.material.color = _component.Color;
            }
        }
    }
}