using BehaviourAPI.Core;
using BehaviourAPI.Core.Actions;
using BehaviourAPI.Core.Perceptions;
using BehaviourAPI.StateMachines;
using BehaviourAPI.UnityToolkit;
using MelenitasDev.SoundsGood;
using UnityEngine;

public class EnemyUdu : EnemyBase
{
    [SerializeField] private float _velocidad = 2f;
    [SerializeField] private float _velocidadHuida = 3f;
    [SerializeField] private float _rangoVision = 7f; //distancia a la que ve al jugador
    [SerializeField] private float _rangoHuida = 4f; //distancia a la que huye
    [SerializeField] private float _rangoDefensa = 1.5f; //distancia a la que se esconde
    [SerializeField] private float _toleranciaEje = 0.3f; //margen para estar alineado
    [SerializeField] private float _distanciaPared = 1.5f; //a que distancia mira si hay pared
    [SerializeField] private float _tiempoAturdido = 2f;
    [SerializeField] private Color _colorAturdido = new Color(0.8f, 1f, 1f);
    [SerializeField] private float _tiempoEmpujon = 0.2f; //tiempo sin moverse tras el golpe
    [SerializeField] private float _duracionMuerte = 0.6f; //lo que dura la animacion de morir
    [SerializeField] private GameObject _poof;

    public bool estaAturdido;

    private SpriteRenderer _visual;
    private Animator _animator;
    private FSM _fsmUdu;
    private PushPerception _golpeFrisbee;
    private PushPerception _sinVida;
    private Vector2 _direccionDisparo = Vector2.left; //hacia donde apunta el canon
    private bool _escondido;
    private float _tiempoEmpujado;
    private float _tiempoMuriendo;

    private void Start()
    {
        _visual = GetComponentInChildren<SpriteRenderer>();
        _animator = GetComponentInChildren<Animator>();

        _fsmUdu = new FSM();

        // Nivel 1
        State activo = _fsmUdu.CreateState("Activo", new FunctionalAction(null, ActivoActualizar, ActivoSalir)); //luego sera el arbol
        State aturdido = _fsmUdu.CreateState("Aturdido", new FunctionalAction(AturdidoEntrar, AturdidoActualizar, AturdidoSalir));
        State morir = _fsmUdu.CreateState("Morir", new FunctionalAction(MorirEntrar, MorirActualizar, null));

        // Transiciones nivel 1
        StateTransition golpeado = _fsmUdu.CreateTransition("Golpeado por frisbee", activo, aturdido, statusFlags: StatusFlags.None);
        _golpeFrisbee = new PushPerception(golpeado);
        _fsmUdu.CreateTransition("Stun terminado", aturdido, activo, new UnityTimePerception(_tiempoAturdido));
        StateTransition muere = _fsmUdu.CreateTransition("Sin vida", aturdido, morir, statusFlags: StatusFlags.None);
        _sinVida = new PushPerception(muere);

        _fsmUdu.Start();
    }

    private void Update()
    {
        _fsmUdu.Update();
    }

    public override void Aturdir()
    {
        _golpeFrisbee.Fire();
    }

    public override void Die()
    {
        _sinVida.Fire();
    }

    public override void OnSwordHit()
    {
        if (!estaAturdido) return; //solo se le puede pegar aturdido

        _tiempoEmpujado = _tiempoEmpujon;
        base.OnSwordHit();
    }

    private float DistanciaJugador()
    {
        return Vector2.Distance(_rb.position, PlayerController.Instance.transform.position);
    }

    //Provisional, luego sera el arbol de comportamiento
    private Status ActivoActualizar()
    {
        if (_tiempoEmpujado > 0f) //dejar que lo empujen
        {
            _tiempoEmpujado -= Time.deltaTime;
            return Status.Running;
        }

        bool esconder = DistanciaJugador() < _rangoDefensa;

        if (esconder != _escondido) //entrar o salir de la defensa
        {
            _escondido = esconder;
            _animator.Play(_escondido ? "Esconderse" : "Salir");
        }

        if (_escondido) _rb.linearVelocity = Vector2.zero;
        else if (DistanciaJugador() < _rangoHuida) Huir();
        else if (DistanciaJugador() < _rangoVision) Alinear();
        else Esperar();

        return Status.Running;
    }

    private void ActivoSalir()
    {
        _escondido = false;
        _rb.linearVelocity = Vector2.zero;
    }

    private void Esperar()
    {
        _rb.linearVelocity = Vector2.zero;
        _animator.Play("Quieto");
    }

    //Huir
    private void Huir()
    {
        Vector2 alejarse = (_rb.position - (Vector2)PlayerController.Instance.transform.position).normalized;
        float[] angulos = { 0f, 45f, -45f, 90f, -90f, 135f, -135f };

        foreach (float angulo in angulos)
        {
            Vector2 direccion = Quaternion.Euler(0f, 0f, angulo) * alejarse; //girar la direccion

            if (HayPared(direccion)) continue;

            _rb.linearVelocity = direccion * _velocidadHuida; //primera libre
            break;
        }

        _animator.Play("Huir");
        Orientar(-alejarse);
    }

    //Pared
    private bool HayPared(Vector2 direccion)
    {
        foreach (RaycastHit2D choque in Physics2D.CircleCastAll(_rb.position, 0.2f, direccion, _distanciaPared))
        {
            if (choque.collider.isTrigger) continue;

            if (choque.rigidbody == null || choque.rigidbody.bodyType != RigidbodyType2D.Dynamic) return true; //ni jugador ni enemigo
        }

        return false;
    }

    //Alinear
    private void Alinear()
    {
        Vector2 haciaJugador = (Vector2)PlayerController.Instance.transform.position - _rb.position;
        float x = Mathf.Abs(haciaJugador.x);
        float y = Mathf.Abs(haciaJugador.y);

        Vector2 mover;
        float desfase;

        if (y < x) //alinearse en Y y disparar en X
        {
            _direccionDisparo = new Vector2(Mathf.Sign(haciaJugador.x), 0f);
            mover = new Vector2(0f, Mathf.Sign(haciaJugador.y));
            desfase = y;
        }
        else //alinearse en X y disparar en Y
        {
            _direccionDisparo = new Vector2(0f, Mathf.Sign(haciaJugador.y));
            mover = new Vector2(Mathf.Sign(haciaJugador.x), 0f);
            desfase = x;
        }

        if (desfase > _toleranciaEje) _rb.linearVelocity = mover * _velocidad; //aun no esta alineado
        else _rb.linearVelocity = Vector2.zero;

        _animator.Play("Quieto");
        Orientar(_direccionDisparo);
    }

    //Orientar
    private void Orientar(Vector2 direccion)
    {
        if (Mathf.Abs(direccion.x) >= Mathf.Abs(direccion.y)) //el sprite mira a la izquierda
        {
            _visual.flipX = direccion.x > 0f;
            _visual.transform.rotation = Quaternion.identity;
        }
        else
        {
            _visual.flipX = false;
            _visual.transform.rotation = Quaternion.Euler(0f, 0f, direccion.y > 0f ? -90f : 90f);
        }
    }

    private void AturdidoEntrar()
    {
        estaAturdido = true;
        _rb.linearVelocity = Vector2.zero;
        _visual.color = _colorAturdido;
        _animator.Play("Quieto");
        Orientar(_direccionDisparo);
    }

    private Status AturdidoActualizar()
    {
        if (_tiempoEmpujado > 0f) _tiempoEmpujado -= Time.deltaTime; //dejar que lo empujen
        else _rb.linearVelocity = Vector2.zero;

        return Status.Running;
    }

    private void AturdidoSalir()
    {
        estaAturdido = false;
        _visual.color = Color.white;
    }

    private void MorirEntrar()
    {
        _rb.simulated = false;
        _visual.color = Color.white;
        _tiempoMuriendo = 0f;
        _animator.Play("Morir");
        new Sound(SFX.MuerteEnemigo).SetOutput(Output.SFX).SetRandomPitch().Play();
    }

    private Status MorirActualizar()
    {
        _tiempoMuriendo += Time.deltaTime;

        if (_tiempoMuriendo < _duracionMuerte) return Status.Running;

        if (_poof != null) Instantiate(_poof, transform.position, Quaternion.identity); //polvo
        base.Die();
        return Status.Success;
    }
}
