using System.Collections.Generic;
using BehaviourAPI.Core;
using BehaviourAPI.Core.Actions;
using BehaviourAPI.Core.Perceptions;
using BehaviourAPI.StateMachines;
using BehaviourAPI.UnityToolkit;
using MelenitasDev.SoundsGood;
using UnityEngine;

public class EnemyBat : EnemyBase
{
    [SerializeField] private float _velocidad = 2.5f;
    [SerializeField] private float _pesoObjetivo = 2f;
    [SerializeField] private float _radioSeparacion = 1.5f; //distancia a la que se molestan
    [SerializeField] private float _pesoSeparacion = 4f; //cuanto importa separarse
    [SerializeField] private float _pesoCohesion = 1f; //cuanto importa juntarse
    [SerializeField] private float _pesoAlineacion = 1f; //cuanto importa ir en la misma direccion
    [SerializeField] private float _radioVecinos = 6f; //hasta donde veo
    [SerializeField] private float _anguloVision = 270f; //grados que veo
    [SerializeField] private float _radioUnion = 2f; //distancia para juntarse
    [SerializeField] private float _radioDeambular = 3f; //lo lejos que elige el siguiente punto
    [SerializeField] private float _radioHuida = 4f; //distancia a la que huye del jugador
    [SerializeField] private float _velocidadHuida = 3.5f;
    [SerializeField] private float _distanciaAtaque = 1.5f; //distancia para animacion de atacar
    [SerializeField] private float _distanciaPared = 1.5f; //a que distancia mira si hay pared
    [SerializeField] private float _tiempoAturdido = 2f;
    [SerializeField] private Color _colorAturdido = new Color(0.8f, 1f, 1f);
    [SerializeField] private float _tiempoEmpujon = 0.2f; //tiempo sin moverse tras el golpe
    [SerializeField] private float _duracionMuerte = 0.5f; //lo que dura la animacion de morir
    [SerializeField] private GameObject _poof;

    public Manada manada; //Manada del murcielago
    public bool estaAturdido;

    private static List<EnemyBat> _murcielagos = new List<EnemyBat>(); //lista compartida de murcielagos vivos
    private SpriteRenderer _visual;
    private Animator _animator;
    private FSM _fsmBat;
    private FSM _fsmActivo;
    private PushPerception _golpeFrisbee;
    private PushPerception _sinVida;
    private float _tiempoEmpujado;
    private float _tiempoMuriendo;
    private Vector2 _puntoDeambular;
    private float _tiempoDeambulando;

    private void Start()
    {
        _visual = GetComponentInChildren<SpriteRenderer>();
        _animator = GetComponentInChildren<Animator>();

        _fsmBat = new FSM();
        _fsmActivo = new FSM();

        // Nivel 1
        State activo = _fsmBat.CreateState("Activo", new SubsystemAction(_fsmActivo));
        State aturdido = _fsmBat.CreateState("Aturdido", new FunctionalAction(AturdidoEntrar, AturdidoActualizar, AturdidoSalir));
        State morir = _fsmBat.CreateState("Morir", new FunctionalAction(MorirEntrar, MorirActualizar, null));

        // Nivel 2
        State solitario = _fsmActivo.CreateState("Movimiento solitario", new FunctionalAction(null, SolitarioActualizar, null));
        State enManada = _fsmActivo.CreateState("Movimiento en manada", new FunctionalAction(null, EnManadaActualizar, null));
        State ataque = _fsmActivo.CreateState("Ataque", new FunctionalAction(null, AtaqueActualizar, AtaqueSalir));

        // Transiciones nivel 2
        _fsmActivo.CreateTransition("Encuentro con miembro", solitario, enManada, new ConditionPerception(ManadaTranquila));
        _fsmActivo.CreateTransition("Encuentro con 2 o mas", solitario, ataque, new ConditionPerception(ManadaAtacando));
        _fsmActivo.CreateTransition("Manada de 3 o mas", enManada, ataque, new ConditionPerception(ManadaAtacando));
        _fsmActivo.CreateTransition("Manada deshecha", enManada, solitario, new ConditionPerception(Solo));
        _fsmActivo.CreateTransition("Queda 1 miembro", ataque, solitario, new ConditionPerception(Solo));
        _fsmActivo.CreateTransition("Vuelve a la manada", ataque, enManada, new ConditionPerception(ManadaTranquila));

        // Transiciones nivel 1
        StateTransition golpeado = _fsmBat.CreateTransition("Golpeado por frisbee", activo, aturdido, statusFlags: StatusFlags.None);
        _golpeFrisbee = new PushPerception(golpeado);
        _fsmBat.CreateTransition("Stun terminado", aturdido, activo, new UnityTimePerception(_tiempoAturdido));
        StateTransition muereActivo = _fsmBat.CreateTransition("Sin vida activo", activo, morir, statusFlags: StatusFlags.None);
        StateTransition muereAturdido = _fsmBat.CreateTransition("Sin vida aturdido", aturdido, morir, statusFlags: StatusFlags.None);
        _sinVida = new PushPerception(muereActivo, muereAturdido);

        _fsmBat.Start();
    }

    private void OnEnable()
    {
        _murcielagos.Add(this); //apuntarse a la lista
    }

    private void OnDisable()
    {
        _murcielagos.Remove(this); //borrarse de la lista

        if (manada != null) manada.Quitar(this); //salir de la manada
    }

    private void Update()
    {
        if (!estaAturdido && _rb.simulated) BuscarManada(); //ni aturdido ni muerto
        _fsmBat.Update();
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
        _tiempoEmpujado = _tiempoEmpujon;
        base.OnSwordHit();
    }

    //Solo hace dano atacando
    protected override void OnCollisionStay2D(Collision2D collision)
    {
        if (estaAturdido || !ManadaAtacando()) return;

        base.OnCollisionStay2D(collision);
    }

    private bool Solo()
    {
        return manada == null;
    }

    private bool ManadaTranquila()
    {
        return manada != null && !manada.atacando;
    }

    private bool ManadaAtacando()
    {
        return manada != null && manada.atacando;
    }

    private bool JugadorCerca()
    {
        return Vector2.Distance(transform.position, PlayerController.Instance.transform.position) < _radioHuida;
    }

    private Status SolitarioActualizar()
    {
        Mover(HuirODeambular(), JugadorCerca() ? _velocidadHuida : _velocidad);
        return Status.Running;
    }

    private Status EnManadaActualizar()
    {
        if (manada == null) return Status.Running; //se acaba de deshacer

        if (manada.Lider == this) manada.objetivo = HuirODeambular(); //el lider decide

        Mover(manada.objetivo, manada.Lider.JugadorCerca() ? _velocidadHuida : _velocidad);
        return Status.Running;
    }

    private Status AtaqueActualizar()
    {
        Vector2 jugador = PlayerController.Instance.transform.position;

        Mover(jugador, _velocidad);

        if (Vector2.Distance(_rb.position, jugador) < _distanciaAtaque) _animator.Play("Atacar");
        else _animator.Play("Volar");

        return Status.Running;
    }

    private void AtaqueSalir()
    {
        _animator.Play("Volar");
    }

    private void AturdidoEntrar()
    {
        estaAturdido = true;
        _rb.linearVelocity = Vector2.zero;
        _visual.color = _colorAturdido;
        _animator.speed = 0f; //se queda quieto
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
        _animator.speed = 1f;
    }

    private void MorirEntrar()
    {
        if (manada != null) manada.Quitar(this); //avisar a la manada
        _murcielagos.Remove(this);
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

    //Huir o deambular
    private Vector2 HuirODeambular()
    {
        if (JugadorCerca())
        {
            Vector2 alejarse = (_rb.position - (Vector2)PlayerController.Instance.transform.position).normalized;
            float[] angulos = { 0f, 45f, -45f, 90f, -90f, 135f, -135f };

            foreach (float angulo in angulos)
            {
                Vector2 direccion = Quaternion.Euler(0f, 0f, angulo) * alejarse; //girar la direccion

                if (!HayPared(direccion)) return _rb.position + direccion * _distanciaPared; //primera libre
            }

            return _rb.position + alejarse;
        }

        _tiempoDeambulando -= Time.deltaTime;

        if (_tiempoDeambulando <= 0f || Vector2.Distance(_rb.position, _puntoDeambular) < 0.3f) //he llegado o tardo mucho
        {
            _puntoDeambular = _rb.position + Random.insideUnitCircle * _radioDeambular;
            _tiempoDeambulando = 2f;
        }

        return _puntoDeambular;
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

    //Buscar manada
    private void BuscarManada()
    {
        foreach (EnemyBat otro in _murcielagos)
        {
            if (otro == this) continue;

            if (Vector2.Distance(_rb.position, otro._rb.position) < _radioUnion) Manada.Juntar(this, otro); //esta cerca, juntarse
        }
    }

    private void Mover(Vector2 destino, float velocidadMaxima)
    {
        if (_tiempoEmpujado > 0f) //dejar que lo empujen
        {
            _tiempoEmpujado -= Time.deltaTime;
            return;
        }

        //Direccion objetivo
        Vector2 haciaDestino = destino - _rb.position;

        //Velocidad enemigo
        Vector2 velocidadDeseada = haciaDestino.normalized * velocidadMaxima;
        Vector2 fuerza = (velocidadDeseada - _rb.linearVelocity) * _pesoObjetivo; //Compensar velocidad
        fuerza += Separacion() * _pesoSeparacion; //Separacion
        fuerza += Cohesion() * _pesoCohesion; //Cohesion
        fuerza += Alineacion() * _pesoAlineacion; //Alineacion
        _rb.linearVelocity += fuerza * Time.deltaTime; //aceleracion para alcanzar el grupo
        _rb.linearVelocity = Vector2.ClampMagnitude(_rb.linearVelocity, velocidadMaxima);

        _visual.flipX = _rb.linearVelocity.x > 0f;
    }

    //Vecinos
    private bool EsVecino(EnemyBat otro)
    {
        if (manada == null || otro.manada != manada) return false; //no es de mi manada

        Vector2 haciaOtro = otro._rb.position - _rb.position;

        if (haciaOtro.magnitude > _radioVecinos) return false; //esta lejos

        return Vector2.Angle(_rb.linearVelocity, haciaOtro) < _anguloVision / 2f; //esta dentro de mi vision
    }

    //Separacion
    private Vector2 Separacion()
    {
        Vector2 separacion = Vector2.zero;

        foreach (EnemyBat otro in _murcielagos)
        {
            if (otro == this || !EsVecino(otro)) continue; 

            Vector2 alejarse = _rb.position - otro._rb.position; //direccion contraria al otro

            if (alejarse.magnitude < _radioSeparacion) separacion += alejarse.normalized; //sumar si esta cerca
        }

        return separacion;
    }

    //Cohesion
    private Vector2 Cohesion()
    {
        Vector2 centro = Vector2.zero;
        int cantidad = 0;

        foreach (EnemyBat otro in _murcielagos)
        {
            if (otro == this || !EsVecino(otro)) continue;

            centro += otro._rb.position; //sumar su posicion
            cantidad++;
        }

        if (cantidad == 0) return Vector2.zero; //devuelve si solo hay uno

        centro /= cantidad; //punto medio de los demas

        return centro - _rb.position; //direccion hacia el centro
    }

    //Alineacion
    private Vector2 Alineacion()
    {
        Vector2 velocidadMedia = Vector2.zero;
        int cantidad = 0;

        foreach (EnemyBat otro in _murcielagos)
        {
            if (otro == this || !EsVecino(otro)) continue;

            velocidadMedia += otro._rb.linearVelocity; //sumar su velocidad
            cantidad++;
        }

        if (cantidad == 0) return Vector2.zero; //devuelve si solo hay uno

        velocidadMedia /= cantidad; //velocidad media de los demas

        return velocidadMedia - _rb.linearVelocity; //lo que me falta para ir como ellos
    }
}
