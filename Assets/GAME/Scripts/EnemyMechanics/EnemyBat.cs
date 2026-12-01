using System.Collections.Generic;
using BehaviourAPI.Core;
using BehaviourAPI.Core.Actions;
using BehaviourAPI.Core.Perceptions;
using BehaviourAPI.StateMachines;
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

    public Manada manada; //Manada del murcielago

    private static List<EnemyBat> _murcielagos = new List<EnemyBat>(); //lista compartida de murcielagos vivos
    private SpriteRenderer _visual;
    private Animator _animator;
    private FSM _fsmActivo;
    private Vector2 _puntoDeambular;
    private float _tiempoDeambulando;

    private void Start()
    {
        _visual = GetComponentInChildren<SpriteRenderer>();
        _animator = GetComponentInChildren<Animator>();

        _fsmActivo = new FSM();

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

        _fsmActivo.Start();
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
        BuscarManada();
        _fsmActivo.Update();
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

    //Huir o deambular
    private Vector2 HuirODeambular()
    {
        if (JugadorCerca())
        {
            Vector2 alejarse = _rb.position - (Vector2)PlayerController.Instance.transform.position;
            return _rb.position + alejarse; //punto en direccion contraria
        }

        _tiempoDeambulando -= Time.deltaTime;

        if (_tiempoDeambulando <= 0f || Vector2.Distance(_rb.position, _puntoDeambular) < 0.3f) //he llegado o tardo mucho
        {
            _puntoDeambular = _rb.position + Random.insideUnitCircle * _radioDeambular;
            _tiempoDeambulando = 2f;
        }

        return _puntoDeambular;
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
